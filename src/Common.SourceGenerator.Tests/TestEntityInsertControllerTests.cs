using Common.SourceGenerator.Tests.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;

namespace Common.SourceGenerator.Tests;

public sealed class TestEntityInsertControllerTests
{
    // PostgreSQL stores timestamps with microsecond precision, so values round-tripped
    // through the database can be slightly earlier than the clock reading taken in-process.
    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task InsertAsyncCreatesEntitiesWithSuppliedValues()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var createdAt = DateTimeOffset.UtcNow.AddDays(-1);
        var updatedAt = DateTimeOffset.UtcNow.AddHours(-2);

        var controller = new TestEntityInsertController(context);
        var result = await controller.InsertAsync(
            [
                new TestEntityInsert
                {
                    Id = id,
                    TenantId = tenantId,
                    Name = "ABC123",
                    Quantity = 7,
                    CreatedAt = createdAt,
                    UpdatedAt = updatedAt,
                },
            ],
            CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(result);
        Assert.Equal(new[] { id }, Assert.IsAssignableFrom<Guid[]>(created.Value));

        context.ChangeTracker.Clear();
        var entity = await context.TestEntities
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == id);

        Assert.Equal(tenantId, entity.TenantId);
        Assert.Equal("ABC123", entity.Name);
        Assert.Equal(7, entity.Quantity);
        Assert.Equal(0, entity.Version);
        Assert.Equal(createdAt, entity.CreatedAt, TimestampTolerance);
        Assert.Equal(updatedAt, entity.UpdatedAt, TimestampTolerance);
    }

    [Fact]
    public async Task InsertAsyncDefaultsTimestamps()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var id = Guid.NewGuid();
        var before = DateTimeOffset.UtcNow;

        var controller = new TestEntityInsertController(context);
        var result = await controller.InsertAsync(
            [
                new TestEntityInsert
                {
                    Id = id,
                    TenantId = Guid.NewGuid(),
                    Name = "ABC123",
                },
            ],
            CancellationToken.None);

        Assert.IsType<CreatedResult>(result);

        context.ChangeTracker.Clear();
        var entity = await context.TestEntities
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == id);

        Assert.True(entity.CreatedAt >= before - TimestampTolerance, $"CreatedAt {entity.CreatedAt:O} should not precede {before:O}");
        Assert.Equal(entity.CreatedAt, entity.UpdatedAt, TimestampTolerance);
    }

    [Fact]
    public async Task InsertAsyncRejectsExistingKey()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var entity = await SeedEntityAsync(context, "ABC123");

        // The request context is normally empty; detach the seeded entity so the
        // insert reaches the database and fails on the primary key.
        context.ChangeTracker.Clear();

        var controller = new TestEntityInsertController(context);
        var result = await controller.InsertAsync(
            [
                new TestEntityInsert
                {
                    Id = entity.Id,
                    TenantId = entity.TenantId,
                    Name = "XYZ789",
                },
            ],
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal(1, await context.TestEntities.CountAsync());
    }

    [Fact]
    public async Task InsertAsyncRejectsDuplicateKeysInRequest()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var id = Guid.NewGuid();

        var controller = new TestEntityInsertController(context);
        var result = await controller.InsertAsync(
            [
                new TestEntityInsert
                {
                    Id = id,
                    TenantId = Guid.NewGuid(),
                    Name = "ABC123",
                },
                new TestEntityInsert
                {
                    Id = id,
                    TenantId = Guid.NewGuid(),
                    Name = "XYZ789",
                },
            ],
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(0, await context.TestEntities.CountAsync());
    }

    private static async Task<TestContext> CreateContextAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();

        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0))
            .Options;

        var context = new TestDbContext(options);
        await context.Database.EnsureCreatedAsync();

        return new TestContext(dataSource, context);
    }

    private static async Task<TestEntity> SeedEntityAsync(TestDbContext context, string name)
    {
        var now = DateTimeOffset.UtcNow;
        var entity = new TestEntity
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Name = name,
            Quantity = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        context.TestEntities.Add(entity);
        await context.SaveChangesAsync();

        return entity;
    }

    private sealed class TestContext(NpgsqlDataSource dataSource, TestDbContext context)
        : IAsyncDisposable
    {
        public TestDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await dataSource.DisposeAsync();
        }
    }
}
