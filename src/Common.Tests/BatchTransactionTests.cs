using Common.Batching;
using Common.Persistence;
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
    public async Task RootBatchMixesStandaloneRequestsAndTransactionBlocks()
    {
        await using var fixture = await CreateFixtureAsync();
        var standaloneId = Guid.CreateVersion7();
        var txParentId = Guid.CreateVersion7();
        var txChildId = Guid.CreateVersion7();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Id = "standalone",
                Method = "POST",
                Path = "/api/test/parents",
                Body = JsonSerializer.SerializeToElement(
                    new CreateParentPayload(standaloneId, "Standalone"),
                    CommonJsonOptions.Default),
            },
            new BatchEntry
            {
                Id = "tx",
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry
                    {
                        Id = "create-parent",
                        Method = "POST",
                        Path = "/api/test/parents",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateParentPayload(txParentId, "Order 100"),
                            CommonJsonOptions.Default),
                    },
                    new BatchEntry
                    {
                        Id = "add-child",
                        Method = "POST",
                        Path = "/api/test/children",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateChildPayload(txChildId, txParentId, "Line 1"),
                            CommonJsonOptions.Default),
                    },
                    // Endpoint that opens its own BeginOrSavepointAsync (like generated PATCH endpoints).
                    new BatchEntry
                    {
                        Id = "finalize",
                        Method = "POST",
                        Path = $"/api/test/parents/{txParentId}/finalize",
                    },
                ],
            },
            new BatchEntry
            {
                Id = "read-back",
                Method = "GET",
                Path = $"/api/test/parents/{txParentId}",
            },
        ];

        var (status, results) = await fixture.SendBatchAsync(entries);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(3, results.Length);

        Assert.Equal(BatchEntryKind.Request, results[0].Kind);
        Assert.Equal(StatusCodes.Status201Created, results[0].Status);

        Assert.Equal(BatchEntryKind.Transaction, results[1].Kind);
        Assert.True(results[1].Committed);
        Assert.Equal(3, results[1].Results!.Count);
        Assert.All(results[1].Results!, r => Assert.InRange(r.Status!.Value, 200, 299));

        Assert.Equal(BatchEntryKind.Request, results[2].Kind);
        Assert.Equal(StatusCodes.Status200OK, results[2].Status);
        Assert.Equal("FINALIZED", results[2].Body!.Value.GetProperty("status").GetString());

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        Assert.True(await db.Parents.AnyAsync(p => p.Id == standaloneId));
        var saved = await db.Parents.Include(p => p.Children).SingleAsync(p => p.Id == txParentId);
        Assert.Equal("FINALIZED", saved.Status);
        Assert.Single(saved.Children);
    }

    [Fact]
    public async Task FailedTransactionBlockRollsBackWithoutAffectingOtherBatchEntries()
    {
        await using var fixture = await CreateFixtureAsync();
        var rolledBackId = Guid.CreateVersion7();
        var keptId = Guid.CreateVersion7();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Id = "failing-tx",
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry
                    {
                        Method = "POST",
                        Path = "/api/test/parents",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateParentPayload(rolledBackId, "Will Roll Back"),
                            CommonJsonOptions.Default),
                    },
                    new BatchEntry { Method = "POST", Path = "/api/test/fail" },
                    new BatchEntry { Method = "POST", Path = $"/api/test/parents/{rolledBackId}/finalize" },
                ],
            },
            new BatchEntry
            {
                Id = "kept",
                Method = "POST",
                Path = "/api/test/parents",
                Body = JsonSerializer.SerializeToElement(
                    new CreateParentPayload(keptId, "Independent"),
                    CommonJsonOptions.Default),
            },
        ];

        var (status, results) = await fixture.SendBatchAsync(entries);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal(2, results.Length);

        Assert.False(results[0].Committed);
        Assert.Equal(2, results[0].Results!.Count);
        Assert.Equal(StatusCodes.Status201Created, results[0].Results![0].Status);
        Assert.Equal(StatusCodes.Status400BadRequest, results[0].Results![1].Status);

        Assert.Equal(StatusCodes.Status201Created, results[1].Status);

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        Assert.False(await db.Parents.AnyAsync(p => p.Id == rolledBackId));
        Assert.True(await db.Parents.AnyAsync(p => p.Id == keptId));
    }

    [Fact]
    public async Task NestedTransactionRollsBackSavepointWhileOuterTransactionContinuesByDefault()
    {
        await using var fixture = await CreateFixtureAsync();
        var parentId = Guid.CreateVersion7();
        var rolledBackChildId = Guid.CreateVersion7();
        var keptChildId = Guid.CreateVersion7();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Id = "outer",
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry
                    {
                        Method = "POST",
                        Path = "/api/test/parents",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateParentPayload(parentId, "Outer Parent"),
                            CommonJsonOptions.Default),
                    },
                    new BatchEntry
                    {
                        Id = "inner-fail",
                        Kind = BatchEntryKind.Transaction,
                        Operations =
                        [
                            new BatchEntry
                            {
                                Method = "POST",
                                Path = "/api/test/children",
                                Body = JsonSerializer.SerializeToElement(
                                    new CreateChildPayload(rolledBackChildId, parentId, "Rolled Back Line"),
                                    CommonJsonOptions.Default),
                            },
                            new BatchEntry { Method = "POST", Path = "/api/test/fail" },
                        ],
                    },
                    new BatchEntry
                    {
                        Method = "POST",
                        Path = "/api/test/children",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateChildPayload(keptChildId, parentId, "Kept Line"),
                            CommonJsonOptions.Default),
                    },
                ],
            },
        ];

        var (status, results) = await fixture.SendBatchAsync(entries);

        Assert.Equal(StatusCodes.Status200OK, status);
        var outer = Assert.Single(results);
        Assert.True(outer.Committed);
        Assert.Equal(3, outer.Results!.Count);
        Assert.Equal(StatusCodes.Status201Created, outer.Results[0].Status);
        Assert.Equal(BatchEntryKind.Transaction, outer.Results[1].Kind);
        Assert.False(outer.Results[1].Committed);
        Assert.Equal(StatusCodes.Status201Created, outer.Results[2].Status);

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        var saved = await db.Parents.Include(p => p.Children).SingleAsync(p => p.Id == parentId);
        var child = Assert.Single(saved.Children);
        Assert.Equal(keptChildId, child.Id);
    }

    [Fact]
    public async Task NestedTransactionWithAbortParentOnFailureRollsBackOuterTransaction()
    {
        await using var fixture = await CreateFixtureAsync();
        var parentId = Guid.CreateVersion7();
        var childId = Guid.CreateVersion7();

        BatchEntry[] entries =
        [
            new BatchEntry
            {
                Id = "outer",
                Kind = BatchEntryKind.Transaction,
                Operations =
                [
                    new BatchEntry
                    {
                        Method = "POST",
                        Path = "/api/test/parents",
                        Body = JsonSerializer.SerializeToElement(
                            new CreateParentPayload(parentId, "Outer Parent"),
                            CommonJsonOptions.Default),
                    },
                    new BatchEntry
                    {
                        Id = "inner-abort",
                        Kind = BatchEntryKind.Transaction,
                        AbortParentOnFailure = true,
                        Operations =
                        [
                            new BatchEntry
                            {
                                Method = "POST",
                                Path = "/api/test/children",
                                Body = JsonSerializer.SerializeToElement(
                                    new CreateChildPayload(childId, parentId, "Line"),
                                    CommonJsonOptions.Default),
                            },
                            new BatchEntry { Method = "POST", Path = "/api/test/fail" },
                        ],
                    },
                    new BatchEntry
                    {
                        Id = "should-not-run",
                        Method = "POST",
                        Path = $"/api/test/parents/{parentId}/finalize",
                    },
                ],
            },
        ];

        var (status, results) = await fixture.SendBatchAsync(entries);

        Assert.Equal(StatusCodes.Status200OK, status);
        var outer = Assert.Single(results);
        Assert.False(outer.Committed);
        Assert.Equal(2, outer.Results!.Count);
        Assert.False(outer.Results[1].Committed);

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        Assert.False(await db.Parents.AnyAsync(p => p.Id == parentId));
    }

    [Fact]
    public async Task BeginOrSavepointAsyncRollsBackOnDisposeWithoutCommit()
    {
        await using var fixture = await CreateFixtureAsync();
        var outerParentId = Guid.CreateVersion7();
        var innerChildId = Guid.CreateVersion7();

        await using (var scope = fixture.App.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BatchTestDbContext>();

            await using var outer = await db.Database.BeginOrSavepointAsync();
            Assert.False(outer.IsSavepoint);

            db.Parents.Add(new BatchParent { Id = outerParentId, Name = "Outer", Status = "DRAFT" });
            await db.SaveChangesAsync();

            await using (var inner = await db.Database.BeginOrSavepointAsync())
            {
                Assert.True(inner.IsSavepoint);
                db.Children.Add(new BatchChild { Id = innerChildId, ParentId = outerParentId, Description = "Temp" });
                await db.SaveChangesAsync();
                // Disposes without CommitAsync -> rolls back savepoint only.
            }

            await outer.CommitAsync();
        }

        await using var verifyScope = fixture.App.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<BatchTestDbContext>();
        var parent = await verifyDb.Parents.Include(p => p.Children).SingleAsync(p => p.Id == outerParentId);
        Assert.Empty(parent.Children);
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

        app.MapGet("/api/test/parents/{id:guid}", async (Guid id, BatchTestDbContext db, CancellationToken ct) =>
        {
            var parent = await db.Parents.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
            return parent is null ? Results.NotFound() : Results.Ok(new { id = parent.Id, status = parent.Status });
        }).RequireAuthorization();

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
            await using var tx = await db.Database.BeginOrSavepointAsync(ct);
            var updated = await db.Parents
                .Where(p => p.Id == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Status, "FINALIZED"), ct);

            if (updated == 0)
            {
                return Results.NotFound();
            }

            await tx.CommitAsync(ct);
            return Results.Ok(new { finalized = true });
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

        public async Task<(int StatusCode, BatchEntryResult[] Results)> SendBatchAsync(IReadOnlyList<BatchEntry> entries)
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

            var responseFeature = new HttpResponseFeature();
            features.Set<IHttpRequestFeature>(requestFeature);
            features.Set<IHttpResponseFeature>(responseFeature);
            features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(responseStream));

            await server.SendAsync(features);

            responseStream.Position = 0;
            var results = await JsonSerializer.DeserializeAsync<BatchEntryResult[]>(
                responseStream,
                CommonJsonOptions.Default);

            return (responseFeature.StatusCode, results!);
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
