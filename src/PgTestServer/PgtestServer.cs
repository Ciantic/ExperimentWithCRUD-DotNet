using System.Net;
using System.Net.Sockets;
using Npgsql;

namespace PgTestServer;

/// <summary>
/// Runs one PostgreSQL container for all test processes and hands out one
/// isolated database per test.
/// </summary>
public sealed class PgtestServer
{
    // For TimescaleDB, use "docker.io/timescale/timescaledb:latest-pg18" and ensure
    // the extension setup in AttachAsync.
    private const string Image = "docker.io/library/postgres:18";
    private const string User = "postgres";
    private const string Password = "postgres";
    private const string DatabaseName = "postgres";
    private const int PoolSize = 5;

    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectAttemptTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    private static readonly SemaphoreSlim Starting = new(1, 1);
    private static readonly Lazy<Registry> SharedRegistry = new(Registry.Open);
    private static readonly Lazy<long> StartedAtNanos = new(
        () => (DateTimeOffset.UtcNow - DateTimeOffset.UnixEpoch).Ticks * 100);

    private static PgtestServer? _started;
    private static long _counter;

    private PgtestServer(int port) => Port = port;

    /// <summary>The local port the PostgreSQL wire protocol is served on.</summary>
    public int Port { get; }

    /// <summary>
    /// Attaches to the shared container, starting it if no process uses one yet.
    /// </summary>
    public static async Task<PgtestServer> StartAsync()
    {
        await Starting.WaitAsync().ConfigureAwait(false);
        try
        {
            return _started ??= await AttachAsync().ConfigureAwait(false);
        }
        finally
        {
            Starting.Release();
        }
    }

    /// <summary>
    /// Creates a fresh database and a pooled data source connected to it.
    /// Database-level isolation keeps database-wide APIs such as EF Core's
    /// <c>EnsureCreated</c> and migrations working as they would in production.
    /// </summary>
    public async Task<NpgsqlDataSource> DatabaseAsync()
    {
        var name = $"test_{Environment.ProcessId}_{StartedAtNanos.Value}_{Interlocked.Increment(ref _counter) - 1}";

        await using (var admin = new NpgsqlConnection(ConnectionString(Port)))
        {
            await admin.OpenAsync().ConfigureAwait(false);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            await command.ExecuteNonQueryAsync().ConfigureAwait(false);
        }

        return NpgsqlDataSource.Create(ConnectionString(Port, database: name, usePool: true));
    }

    private static async Task<PgtestServer> AttachAsync()
    {
        var registry = SharedRegistry.Value;
        using var slot = registry.Lock();
        registry.Prune();
        registry.Register();

        var info = registry.Info();
        if (info is not null && info.Image == Image && await ProbeAsync(info.Port).ConfigureAwait(false))
        {
            return new PgtestServer(info.Port);
        }

        if (info is not null)
        {
            Podman.Remove(info.Container);
        }

        var port = FreePort();
        var container = ContainerName(port);
        await Podman.StartAsync(container, port, Image).ConfigureAwait(false);

        // Wait for connections. The plain image has no TimescaleDB, but a bundled
        // one needs `CREATE EXTENSION` here.
        var connection = await ConnectAsync(port).ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);

        var server = new PgtestServer(port);
        registry.WriteInfo(new ServerInfo(Image, container, port));
        return server;
    }

    private static async Task<NpgsqlConnection> ConnectAsync(int port)
    {
        var deadline = DateTime.UtcNow + StartupTimeout;

        while (true)
        {
            string error;
            try
            {
                using var attempt = new CancellationTokenSource(ConnectAttemptTimeout);
                var connection = new NpgsqlConnection(ConnectionString(port));
                try
                {
                    await connection.OpenAsync(attempt.Token).ConfigureAwait(false);
                    return connection;
                }
                catch
                {
                    await connection.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }
            catch (OperationCanceledException)
            {
                error = $"connect attempt timed out after {ConnectAttemptTimeout}";
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException($"timed out waiting for the PostgreSQL container: {error}");
            }

            await Task.Delay(RetryInterval).ConfigureAwait(false);
        }
    }

    private static async Task<bool> ProbeAsync(int port)
    {
        using var timeout = new CancellationTokenSource(ProbeTimeout);
        try
        {
            await using var connection = new NpgsqlConnection(ConnectionString(port));
            await connection.OpenAsync(timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ConnectionString(int port, string? database = null, bool usePool = false)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = port,
            Username = User,
            Password = Password,
            Database = database ?? DatabaseName,
        };

        if (usePool)
        {
            builder.MaxPoolSize = PoolSize;
            builder.MinPoolSize = 1;
        }

        return builder.ConnectionString;
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        try
        {
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static string ContainerName(int port) => $"pgtest-{NativeMethods.GetEuid()}-{port}";
}
