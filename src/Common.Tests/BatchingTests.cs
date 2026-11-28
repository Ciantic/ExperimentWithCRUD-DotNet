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
    public void EmptyOperationsFailsValidation()
    {
        var request = new BatchRequest { Operations = [] };
        var results = Validate(request);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(BatchRequest.Operations)));
    }

    [Fact]
    public void DuplicateOperationIdsFailValidation()
    {
        var request = new BatchRequest
        {
            Operations =
            [
                new BatchOperation { Id = "op1", Method = "GET", Path = "/api/a" },
                new BatchOperation { Id = "op1", Method = "GET", Path = "/api/b" },
            ],
        };

        var results = Validate(request);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("Duplicate", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("TRACE")]
    [InlineData("CONNECT")]
    [InlineData("")]
    public void UnsupportedHttpMethodFailsValidation(string method)
    {
        var request = new BatchRequest
        {
            Operations = [new BatchOperation { Method = method, Path = "/api/a" }],
        };

        var results = Validate(request);

        Assert.Contains(results, r => r.ErrorMessage!.Contains("Unsupported HTTP method", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("api/a")]
    [InlineData("http://example.com/api/a")]
    [InlineData("//evil.example/api/a")]
    [InlineData("")]
    public void NonRelativePathFailsValidation(string path)
    {
        var request = new BatchRequest
        {
            Operations = [new BatchOperation { Method = "GET", Path = path }],
        };

        var results = Validate(request);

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
    public async Task NonTransactionalBatchExecutesSubRequestsWithIsolatedScopesAndAuth()
    {
        await using var host = await CreateTestHostAsync();

        var request = new BatchRequest
        {
            Transactional = false,
            Operations =
            [
                new BatchOperation { Id = "echo", Method = "GET", Path = "/api/test/echo?msg=hello" },
                new BatchOperation { Id = "fail", Method = "GET", Path = "/api/test/fail" },
                new BatchOperation
                {
                    Id = "post",
                    Method = "POST",
                    Path = "/api/test/protected",
                    Body = JsonSerializer.SerializeToElement(new { Value = 42 }),
                },
            ],
        };

        var (status, body) = await SendBatchAsync(host, request, user: "alice", permissions: ["test:write"]);

        Assert.Equal(StatusCodes.Status200OK, status);
        var response = JsonSerializer.Deserialize<BatchResponse>(body, CommonJsonOptions.Default);
        Assert.NotNull(response);
        Assert.False(response.Transactional);
        Assert.True(response.Committed);
        Assert.Equal(3, response.Results.Count);

        Assert.Equal("echo", response.Results[0].Id);
        Assert.Equal(StatusCodes.Status200OK, response.Results[0].Status);
        Assert.Equal("hello", response.Results[0].Body!.Value.GetProperty("msg").GetString());
        Assert.Equal("alice", response.Results[0].Body!.Value.GetProperty("user").GetString());
        var firstScopeId = response.Results[0].Body!.Value.GetProperty("scopeId").GetString();

        Assert.Equal("fail", response.Results[1].Id);
        Assert.Equal(StatusCodes.Status400BadRequest, response.Results[1].Status);

        Assert.Equal("post", response.Results[2].Id);
        Assert.True(
            response.Results[2].Status == StatusCodes.Status200OK,
            $"Expected 200 but got {response.Results[2].Status}. Body: {response.Results[2].Body}");
        Assert.Equal(42, response.Results[2].Body!.Value.GetProperty("value").GetInt32());
        var secondScopeId = response.Results[2].Body!.Value.GetProperty("scopeId").GetString();

        Assert.NotEqual(firstScopeId, secondScopeId);
    }

    [Fact]
    public async Task SubRequestEnforcesAuthorizationPolicies()
    {
        await using var host = await CreateTestHostAsync();

        var request = new BatchRequest
        {
            Transactional = false,
            Operations =
            [
                new BatchOperation
                {
                    Id = "denied",
                    Method = "POST",
                    Path = "/api/test/protected",
                    Body = JsonSerializer.SerializeToElement(new { Value = 1 }),
                },
            ],
        };

        var (status, body) = await SendBatchAsync(host, request, user: "bob", permissions: []);

        Assert.Equal(StatusCodes.Status200OK, status);
        var response = JsonSerializer.Deserialize<BatchResponse>(body, CommonJsonOptions.Default);
        Assert.NotNull(response);
        Assert.Equal(StatusCodes.Status403Forbidden, response.Results[0].Status);
    }

    [Fact]
    public async Task RecursiveBatchCallReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync();

        var request = new BatchRequest
        {
            Operations = [new BatchOperation { Method = "POST", Path = "/api/batch" }],
        };

        var (status, _) = await SendBatchAsync(host, request, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task ExceedingMaxOperationsReturnsBadRequest()
    {
        await using var host = await CreateTestHostAsync(maxOperations: 2);

        var request = new BatchRequest
        {
            Operations =
            [
                new BatchOperation { Method = "GET", Path = "/api/test/echo?msg=1" },
                new BatchOperation { Method = "GET", Path = "/api/test/echo?msg=2" },
                new BatchOperation { Method = "GET", Path = "/api/test/echo?msg=3" },
            ],
        };

        var (status, _) = await SendBatchAsync(host, request, user: "alice", permissions: []);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
    }

    [Fact]
    public async Task UnauthenticatedBatchRequestReturnsUnauthorized()
    {
        await using var host = await CreateTestHostAsync();

        var request = new BatchRequest
        {
            Operations = [new BatchOperation { Method = "GET", Path = "/api/test/echo?msg=1" }],
        };

        var (status, _) = await SendBatchAsync(host, request, user: null, permissions: []);

        Assert.Equal(StatusCodes.Status401Unauthorized, status);
    }

    private static List<ValidationResult> Validate(BatchRequest request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }

    private static async Task<TestHost> CreateTestHostAsync(int maxOperations = 100)
    {
        var server = new InMemoryServer();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton<IServer>(server);
        builder.Services.AddDbContext<StubBatchDbContext>();
        builder.Services.AddScoped<ScopeToken>();
        builder.Services.AddBatchTransactions<StubBatchDbContext>(options => options.MaxOperations = maxOperations);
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
        BatchRequest request,
        string? user,
        string[] permissions)
    {
        var json = JsonSerializer.Serialize(request, CommonJsonOptions.Default);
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
