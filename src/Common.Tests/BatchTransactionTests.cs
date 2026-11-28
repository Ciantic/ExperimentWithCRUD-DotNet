using Common.Batching;
using Common.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using PgTestServer;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Common.Tests;

public sealed class BatchTransactionTests
{
    [Fact]
    public async Task TransactionalBatchCommitsMultipleEndpointsTogether()
    {
        await using var fixture = await CreateFixtureAsync();
        var parentId = Guid.CreateVersion7();
        var childId = Guid.CreateVersion7();

        var batch = new BatchRequest
        {
            Transactional = true,
            Operations =
            [
                new BatchOperation
                {
                    Id = "create-parent",
                    Method = "POST",
                    Path = "/api/test/parents",
                    Body = JsonSerializer.SerializeToElement(
                        new CreateParentPayload(parentId, "Order 100"),
                        CommonJsonOptions.Default),
                },
                new BatchOperation
                {
                    Id = "add-child",
                    Method = "POST",
                    Path = "/api/test/children",
                    Body = JsonSerializer.SerializeToElement(
                        new CreateChildPayload(childId, parentId, "Line 1"),
                        CommonJsonOptions.Default),
                },
                new BatchOperation
                {
                    Id = "finalize",
                    Method = "POST",
                    Path = $"/api/test/parents/{parentId}/finalize",
                },
            ],
        };

        var (status, response) = await fixture.SendBatchAsync(batch);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(response.Transactional);
        Assert.True(response.Committed);
        Assert.Equal(3, response.Results.Count);
        Assert.All(response.Results, r => Assert.InRange(r.Status, 200, 299));

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        var saved = await db.Parents.Include(p => p.Children).SingleAsync(p => p.Id == parentId);

        Assert.Equal("FINALIZED", saved.Status);
        var child = Assert.Single(saved.Children);
        Assert.Equal(childId, child.Id);
        Assert.Equal("Line 1", child.Description);
    }

    [Fact]
    public async Task TransactionalBatchRollsBackEarlierWritesWhenALaterOperationFails()
    {
        await using var fixture = await CreateFixtureAsync();
        var parentId = Guid.CreateVersion7();

        var batch = new BatchRequest
        {
            Transactional = true,
            Operations =
            [
                new BatchOperation
                {
                    Id = "create-parent",
                    Method = "POST",
                    Path = "/api/test/parents",
                    Body = JsonSerializer.SerializeToElement(
                        new CreateParentPayload(parentId, "Order 200"),
                        CommonJsonOptions.Default),
                },
                new BatchOperation
                {
                    Id = "fail-step",
                    Method = "POST",
                    Path = "/api/test/fail",
                },
                new BatchOperation
                {
                    Id = "should-not-run",
                    Method = "POST",
                    Path = $"/api/test/parents/{parentId}/finalize",
                },
            ],
        };

        var (status, response) = await fixture.SendBatchAsync(batch);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(response.Transactional);
        Assert.False(response.Committed);
        Assert.Equal(2, response.Results.Count);
        Assert.Equal(StatusCodes.Status201Created, response.Results[0].Status);
        Assert.Equal(StatusCodes.Status400BadRequest, response.Results[1].Status);

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        Assert.False(await db.Parents.AnyAsync(p => p.Id == parentId));
    }

    [Fact]
    public async Task NonTransactionalBatchKeepsEarlierWritesWhenALaterOperationFails()
    {
        await using var fixture = await CreateFixtureAsync();
        var parentId = Guid.CreateVersion7();

        var batch = new BatchRequest
        {
            Transactional = false,
            Operations =
            [
                new BatchOperation
                {
                    Id = "create-parent",
                    Method = "POST",
                    Path = "/api/test/parents",
                    Body = JsonSerializer.SerializeToElement(
                        new CreateParentPayload(parentId, "Order 300"),
                        CommonJsonOptions.Default),
                },
                new BatchOperation
                {
                    Id = "fail-step",
                    Method = "POST",
                    Path = "/api/test/fail",
                },
            ],
        };

        var (status, response) = await fixture.SendBatchAsync(batch);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.False(response.Transactional);
        Assert.True(response.Committed);
        Assert.Equal(2, response.Results.Count);
        Assert.Equal(StatusCodes.Status201Created, response.Results[0].Status);
        Assert.Equal(StatusCodes.Status400BadRequest, response.Results[1].Status);

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        Assert.True(await db.Parents.AnyAsync(p => p.Id == parentId));
    }

    private static async Task<Fixture> CreateFixtureAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();

        var inMemoryServer = new InMemoryServer();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton<IServer>(inMemoryServer);
        builder.Services.AddDbContext<BatchTestDbContext>(options =>
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0)));
        builder.Services.AddBatchTransactions<BatchTestDbContext>();
        builder.Services.AddPermissionAuthorization();
        builder.Services
            .AddAuthentication(AlwaysAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, AlwaysAuthHandler>(AlwaysAuthHandler.SchemeName, null);
        builder.Services.AddControllers();

        var app = builder.Build();

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
            await db.Database.EnsureCreatedAsync();
        }

        app.UseAuthentication();
        app.UseBatching();
        app.UseRouting();
        app.UseAuthorization();

        app.MapPost("/api/test/parents", async (CreateParentPayload payload, BatchTestDbContext db, CancellationToken ct) =>
        {
            db.Parents.Add(new BatchParent
            {
                Id = payload.Id,
                Name = payload.Name,
                Status = "DRAFT",
            });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/test/parents/{payload.Id}", new { id = payload.Id });
        }).RequireAuthorization();

        app.MapPost("/api/test/children", async (CreateChildPayload payload, BatchTestDbContext db, CancellationToken ct) =>
        {
            db.Children.Add(new BatchChild
            {
                Id = payload.Id,
                ParentId = payload.ParentId,
                Description = payload.Description,
            });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/test/children/{payload.Id}", new { id = payload.Id });
        }).RequireAuthorization();

        app.MapPost("/api/test/parents/{id:guid}/finalize", async (Guid id, BatchTestDbContext db, CancellationToken ct) =>
        {
            var updated = await db.Parents
                .Where(p => p.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Status, "FINALIZED"), ct);

            return updated == 0 ? Results.NotFound() : Results.Ok(new { finalized = true });
        }).RequireAuthorization();

        app.MapPost("/api/test/fail", () => Results.BadRequest(new { error = "simulated failure" }))
            .RequireAuthorization();

        app.MapControllers();

        await app.StartAsync();
        return new Fixture(app, inMemoryServer, dataSource);
    }

    private sealed class Fixture(WebApplication app, InMemoryServer server, NpgsqlDataSource dataSource)
        : IAsyncDisposable
    {
        public WebApplication App { get; } = app;

        public async Task<(int StatusCode, BatchResponse Response)> SendBatchAsync(BatchRequest request)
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

            var responseFeature = new HttpResponseFeature();
            features.Set<IHttpRequestFeature>(requestFeature);
            features.Set<IHttpResponseFeature>(responseFeature);
            features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseStream));

            await server.SendAsync(features);

            responseStream.Position = 0;
            var response = await JsonSerializer.DeserializeAsync<BatchResponse>(
                responseStream,
                CommonJsonOptions.Default);

            return (responseFeature.StatusCode, response!);
        }

        public async ValueTask DisposeAsync()
        {
            await App.StopAsync();
            await App.DisposeAsync();
            await dataSource.DisposeAsync();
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

    private sealed class BatchTestDbContext(DbContextOptions<BatchTestDbContext> options)
        : DbContext(options), IBatchDbContext
    {
        public DbSet<BatchParent> Parents => Set<BatchParent>();

        public DbSet<BatchChild> Children => Set<BatchChild>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<BatchParent>()
                .HasMany(p => p.Children)
                .WithOne()
                .HasForeignKey(c => c.ParentId);
        }
    }

    private sealed record BatchParent
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required string Status { get; init; }
        public List<BatchChild> Children { get; init; } = [];
    }

    private sealed record BatchChild
    {
        public required Guid Id { get; init; }
        public required Guid ParentId { get; init; }
        public required string Description { get; init; }
    }

    private sealed record CreateParentPayload(Guid Id, string Name);

    private sealed record CreateChildPayload(Guid Id, Guid ParentId, string Description);

    private sealed class AlwaysAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestAuth";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, "test-user"),
            };

            var identity = new ClaimsIdentity(claims, SchemeName);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
