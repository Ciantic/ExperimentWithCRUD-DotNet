using InvoiceService;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;
using UserService;

namespace TestBackend;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // --test-db runs against a disposable PostgreSQL container instead of the
        // configured database. The schema is created from both contexts; mock data
        // will come later.
        var useTestDatabase = args.Contains("--test-db", StringComparer.OrdinalIgnoreCase);

        NpgsqlDataSource? testDatabase = null;
        if (useTestDatabase)
        {
            var server = await PgtestServer.StartAsync();
            testDatabase = await server.DatabaseAsync();
        }

        var connectionString = builder.Configuration.GetConnectionString("Postgres")
            ?? "Host=localhost;Port=5432;Database=exampleinvoicing;Username=postgres;Password=postgres";

        builder.Services.AddDbContext<InvoiceDbContext>(options =>
            Configure(options, testDatabase, connectionString));

        builder.Services.AddDbContext<UserDbContext>(options =>
            Configure(options, testDatabase, connectionString));

        var app = builder.Build();

        if (useTestDatabase)
        {
            await EnsureSchemaAsync(app.Services);
        }

        Log.UsingDatabase(
            app.Logger,
            useTestDatabase ? "a disposable PgTestServer database" : "the configured PostgreSQL database");

        app.MapGet("/", () => "Hello World!");

        await app.RunAsync();

        if (testDatabase is not null)
        {
            await testDatabase.DisposeAsync();
        }
    }

    private static void Configure(
        DbContextOptionsBuilder options,
        NpgsqlDataSource? dataSource,
        string connectionString)
    {
        if (dataSource is not null)
        {
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0));
            return;
        }

        options.UseNpgsql(connectionString, npgsql => npgsql.SetPostgresVersion(18, 0));
    }

    private static async Task EnsureSchemaAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();

        // EnsureCreated is database-wide: once the first context creates its tables,
        // the second sees tables and creates nothing. Generate the same DDL from both
        // models instead and apply it idempotently; both map the shared tenant table.
        foreach (var context in new DbContext[]
                 {
                     scope.ServiceProvider.GetRequiredService<UserDbContext>(),
                     scope.ServiceProvider.GetRequiredService<InvoiceDbContext>(),
                 })
        {
            var script = MakeIdempotent(context.Database.GenerateCreateScript());
            await context.Database.ExecuteSqlRawAsync(script);
        }
    }

    private static string MakeIdempotent(string script) =>
        script
            .Replace("CREATE TABLE ", "CREATE TABLE IF NOT EXISTS ", StringComparison.Ordinal)
            .Replace("CREATE UNIQUE INDEX ", "CREATE UNIQUE INDEX IF NOT EXISTS ", StringComparison.Ordinal)
            .Replace("CREATE INDEX ", "CREATE INDEX IF NOT EXISTS ", StringComparison.Ordinal);
}

internal static partial class Log
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Using {Database}")]
    public static partial void UsingDatabase(ILogger logger, string database);
}
