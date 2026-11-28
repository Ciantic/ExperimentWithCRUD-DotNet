using Common.Authorization;
using Common.Batching;
using Common.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Common.Tests;

public sealed class BatchingTests
{
    [Fact]
    public void UnsupportedEntryKindFailsValidation()
    {
        var entry = new BatchEntry { Kind = "parallel", Method = "GET", Path = "/api/a" };
        var results = Validate(entry);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("Unsupported batch entry kind", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptyTransactionEntryFailsValidation()
    {
        var entry = new BatchEntry { Kind = BatchEntryKind.Transaction, Operations = [] };
        var results = Validate(entry);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(BatchEntry.Operations)));
    }

    [Fact]
    public void TransactionEntryWithRequestFieldsFailsValidation()
    {
        var entry = new BatchEntry
        {
            Kind = BatchEntryKind.Transaction,
            Method = "POST",
            Operations = [new BatchEntry { Method = "GET", Path = "/api/a" }],
        };

        var results = Validate(entry);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("cannot specify method, path, or body", StringComparison.Ordinal));
    }

    [Fact]
    public void RequestEntryWithOperationsFailsValidation()
    {
        var entry = new BatchEntry
        {
            Method = "GET",
            Path = "/api/a",
            Operations = [new BatchEntry { Method = "GET", Path = "/api/b" }],
        };

        var results = Validate(entry);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("Request entries cannot specify operations", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("TRACE")]
    [InlineData("CONNECT")]
    [InlineData("")]
    public void UnsupportedHttpMethodFailsValidation(string method)
    {
        var entry = new BatchEntry { Method = method, Path = "/api/a" };
        var results = Validate(entry);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("Unsupported HTTP method", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("api/a")]
    [InlineData("http://example.com/api/a")]
    [InlineData("//evil.example/api/a")]
    [InlineData("")]
    public void NonRelativePathFailsValidation(string path)
    {
        var entry = new BatchEntry { Method = "GET", Path = path };
        var results = Validate(entry);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("relative path", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/api/batch", true)]
    [InlineData("/API/BATCH/", true)]
    [InlineData("/api/batch?x=1", true)]
    [InlineData("/api/batch/nested", true)]
    [InlineData("/api/batches", false)]
    [InlineData("/api/invoices", false)]
    public void IsBatchPathDetectsRecursiveTargets(string path, bool expected)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var executor = new BatchExecutor(
            new BatchPipeline(),
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new BatchOptions()));

        Assert.Equal(expected, executor.IsBatchPath(path));
    }

    [Fact]
    public void AddBatchTransactionsRegistersServicesAndApplicationPartOnce()
    {
        var services = new ServiceCollection();
        services.AddDbContext<StubBatchDbContext>();
        services.AddBatchTransactions<StubBatchDbContext>();
        services.AddBatchTransactions<StubBatchDbContext>();

        using var provider = services.BuildServiceProvider();
        var parts = provider.GetRequiredService<ApplicationPartManager>().ApplicationParts
            .OfType<AssemblyPart>()
            .Where(part => part.Assembly == typeof(BatchController).Assembly)
            .ToArray();

        Assert.Single(parts);
        Assert.NotNull(provider.GetRequiredService<BatchPipeline>());
        Assert.NotNull(provider.GetRequiredService<BatchExecutor>());
    }

    [Fact]
    public async Task RootBatchExecutesSubRequestsWithIsolatedScopesAndAuth()
    {
        await using var host = await CreateTestHostAsync();

        BatchEntry[] entries =
        [
            new BatchEntry { Id = "echo", Method = "GET", Path = "/api/test/echo?msg=hello" },
            new BatchEntry { Id = "fail", Method = "GET", Path = "/api/test/fail" },
            new BatchEntry
            {
                Id = "post",
                Method = "POST",
                Path = "/api/test/protected",
                Body = JsonSerializer.SerializeToElement(new { Value = 42 }),
            },
        ];

        var (status, body) = await SendBatchAsync(host, entries, user: "alice", permissions: ["test:write"]);

        Assert.Equal(StatusCodes.Status200OK, status);
        var results = JsonSerializer.Deserialize<BatchEntryResult[]>(body, CommonJsonOptions.Default);
        Assert.NotNull(results);
        Assert.Equal(3, results.Length);

        Assert.Equal("echo", results[0].Id);
        Assert.Equal(BatchEntryKind.Request, results[0].Kind);
        Assert.Equal(StatusCodes.Status200OK, results[0].Status);
        Assert.Equal("hello", results[0].Body!.Value.GetProperty("msg").GetString());
        Assert.Equal("alice", results[0].Body!.Value.GetProperty("user").GetString());
        var firstScopeId = results[0].Body!.Value.GetProperty("scopeId").GetString();

        Assert.Equal("fail", results[1].Id);
        Assert.Equal(StatusCodes.Status400BadRequest, results[1].Status);

        Assert.Equal("post", results[2].Id);
        Assert.Equal(StatusCodes.Status200OK, results[2].Status);
        Assert.Equal(42, results[2].Body!.Value.GetProperty("value").GetInt32());
        var secondScopeId = results[2].Body!.Value.GetProperty("scopeId").GetString();

        Assert.NotEqual(firstScopeId, secondScopeId);
    }

    [Fact]
    public async Task SubRequestEnforcesAuthorizationPolicies()
    {
        await using var host = await CreateTestHostAsync();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Id = "denied",
                Method = "POST",
                Path = "/api/test/protected",
                Body = JsonSerializer.SerializeToElement(new { Value = 1 }),
            },
        ];

        var (status, body) = await SendBatchAsync(host, entries, user: "bob", permissions: []);

        Assert.Equal(StatusCodes.Status200OK, status);
        var results = JsonSerializer.Deserialize<BatchEntryResult[]>(body, CommonJsonOptions.Default);
        Assert.NotNull(results);
        Assert.Equal(StatusCodes.Status403Forbidden, results[0].Status);
    }

    [Fact]
    public async Task EmptyBatchReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync();

        var (status, _) = await SendBatchAsync(host, [], user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task DuplicateIdsAcrossNestedEntriesReturnBadRequest()
    {
        await using var host = await CreateTestHostAsync();

        BatchEntry[] entries =
        [
            new BatchEntry { Id = "dup", Method = "GET", Path = "/api/test/echo?msg=1" },
            new BatchEntry
            {
                Kind = BatchEntryKind.Transaction,
                Operations = [new BatchEntry { Id = "dup", Method = "GET", Path = "/api/test/echo?msg=2" }],
            },
        ];

        var (status, _) = await SendBatchAsync(host, entries, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task RecursiveBatchCallInsideTransactionReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Kind = BatchEntryKind.Transaction,
                Operations = [new BatchEntry { Method = "POST", Path = "/api/batch" }],
            },
        ];

        var (status, _) = await SendBatchAsync(host, entries, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task ExceedingMaxOperationsAcrossNestedTransactionsReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync(maxOperations: 2);

        BatchEntry[] entries =
        [
            new BatchEntry { Method = "GET", Path = "/api/test/echo?msg=1" },
            new BatchEntry
            {
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry { Method = "GET", Path = "/api/test/echo?msg=2" },
                    new BatchEntry { Method = "GET", Path = "/api/test/echo?msg=3" },
                ],
            },
        ];

        var (status, _) = await SendBatchAsync(host, entries, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task ExceedingMaxTransactionDepthReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync(maxTransactionDepth: 1);

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry
                    {
                        Kind = BatchEntryKind.Transaction,
                        Operations = [new BatchEntry { Method = "GET", Path = "/api/test/echo?msg=1" }],
                    },
                ],
            },
        ];

        var (status, _) = await SendBatchAsync(host, entries, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task UnauthenticatedBatchRequestReturnsUnauthorized()
    {
        await using var host = await CreateTestHostAsync();

        BatchEntry[] entries = [new BatchEntry { Method = "GET", Path = "/api/test/echo?msg=1" }];

        var (status, _) = await SendBatchAsync(host, entries, user: null, permissions: []);

        Assert.Equal(StatusCodes.Status401Unauthorized, status);
    }

    private static List<ValidationResult> Validate(BatchEntry entry)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(entry, new ValidationContext(entry), results, validateAllProperties: true);
        return results;
    }

    private static async Task<TestHost> CreateTestHostAsync(int maxOperations = 100, int maxTransactionDepth = 8)
    {
        var server = new InMemoryServer();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton<IServer>(server);
        builder.Services.AddDbContext<StubBatchDbContext>();
        builder.Services.AddScoped<ScopeToken>();
        builder.Services.AddBatchTransactions<StubBatchDbContext>(options =>
        {
            options.MaxOperations = maxOperations;
            options.MaxTransactionDepth = maxTransactionDepth;
        });
        builder.Services.AddPermissionAuthorization();
        builder.Services
            .AddAuthentication(HeaderAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
        builder.Services.AddControllers();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseBatching();
        app.UseRouting();
        app.UseAuthorization();

        app.MapGet("/api/test/echo", (string? msg, HttpContext ctx, ScopeToken token) =>
            Results.Ok(new { msg, user = ctx.User.Identity?.Name, scopeId = token.Id }));

        app.MapGet("/api/test/fail", () => Results.BadRequest(new { error = "boom" }));

        app.MapPost("/api/test/protected", (Payload payload, ScopeToken token) =>
            Results.Ok(new { value = payload.Value, scopeId = token.Id }))
            .RequireAuthorization("test:write");

        app.MapControllers();

        await app.StartAsync();
        return new TestHost(app, server);
    }

    private static async Task<(int StatusCode, string Body)> SendBatchAsync(
        TestHost host,
        IReadOnlyList<BatchEntry> entries,
        string? user,
        string[] permissions)
    {
        var json = JsonSerializer.Serialize(entries, CommonJsonOptions.Default);
        var bytes = Encoding.UTF8.GetBytes(json);

        using var requestStream = new MemoryStream(bytes, writable: false);
        using var responseStream = new MemoryStream();

        var features = new FeatureCollection();
        var requestFeature = new HttpRequestFeature
        {
            Method = HttpMethods.Post,
            Scheme = "http",
            Protocol = "HTTP/1.1",
            Path = "/api/batch",
            Body = requestStream,
        };
        requestFeature.Headers.Host = "localhost";
        requestFeature.Headers.ContentType = "application/json; charset=utf-8";
        requestFeature.Headers.ContentLength = bytes.Length;

        if (user is not null)
        {
            requestFeature.Headers[HeaderAuthHandler.UserHeader] = user;
        }

        if (permissions.Length > 0)
        {
            requestFeature.Headers[HeaderAuthHandler.PermissionsHeader] = string.Join(',', permissions);
        }

        var responseFeature = new HttpResponseFeature();
        features.Set<IHttpRequestFeature>(requestFeature);
        features.Set<IHttpResponseFeature>(responseFeature);
        features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseStream));

        await host.Server.SendAsync(features);

        responseStream.Position = 0;
        using var reader = new StreamReader(responseStream, Encoding.UTF8);
        return (responseFeature.StatusCode, await reader.ReadToEndAsync());
    }

    private sealed class TestHost(WebApplication app, InMemoryServer server) : IAsyncDisposable
    {
        public InMemoryServer Server { get; } = server;

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class InMemoryServer : IServer
    {
        private Func<IFeatureCollection, Task>? _processAsync;

        public IFeatureCollection Features { get; } = new FeatureCollection();

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull
        {
            _processAsync = async features =>
            {
                var context = application.CreateContext(features);
                Exception? exception = null;
                try
                {
                    await application.ProcessRequestAsync(context);
                }
                catch (Exception ex)
                {
                    exception = ex;
                    throw;
                }
                finally
                {
                    application.DisposeContext(context, exception);
                }
            };
            return Task.CompletedTask;
        }

        public Task SendAsync(IFeatureCollection features) =>
            _processAsync is null
                ? throw new InvalidOperationException("Server has not been started.")
                : _processAsync(features);

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose() { }
    }

    private sealed class ScopeToken
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
    }

    private sealed record Payload(int Value);

    private sealed class StubBatchDbContext(DbContextOptions<StubBatchDbContext> options)
        : DbContext(options), IBatchDbContext;

    private sealed class HeaderAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestHeader";
        public const string UserHeader = "X-Test-User";
        public const string PermissionsHeader = "X-Test-Permissions";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(UserHeader, out var userValues)
                || string.IsNullOrWhiteSpace(userValues.ToString()))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new(ClaimTypes.Name, userValues.ToString()),
            };

            if (Request.Headers.TryGetValue(PermissionsHeader, out var permValues))
            {
                foreach (var perm in permValues.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    claims.Add(new Claim(Permissions.ClaimType, perm));
                }
            }

            var identity = new ClaimsIdentity(claims, SchemeName);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
