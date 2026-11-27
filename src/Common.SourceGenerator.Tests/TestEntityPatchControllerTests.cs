using Common;
using Common.SourceGenerator.Tests.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;

namespace Common.SourceGenerator.Tests;

public sealed class TestEntityPatchControllerTests
{
    [Fact]
    public async Task PatchAsyncUpdatesOnlySuppliedFields()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var entity = await SeedEntityAsync(context, "ABC123");

        var controller = new TestEntityPatchController(context);
        var result = await controller.PatchAsync(
            [
                new TestEntityPatch
                {
                    Id = entity.Id,
                    TenantId = entity.TenantId,
                    Version = entity.Version,
                    Name = new Value<string?>("XYZ789"),
                    Quantity = new Value<int?>(42),
                },
            ],
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);

        context.ChangeTracker.Clear();
        var updated = await context.TestEntities
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == entity.Id);

        Assert.Equal("XYZ789", updated.Name);
        Assert.Equal(42, updated.Quantity);
        Assert.Equal(1, updated.Version);
    }

    [Fact]
    public async Task PatchAsyncSetsExplicitlySuppliedNull()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var entity = await SeedEntityAsync(context, "ABC123");

        var controller = new TestEntityPatchController(context);
        var result = await controller.PatchAsync(
            [
                new TestEntityPatch
                {
                    Id = entity.Id,
                    TenantId = entity.TenantId,
                    Version = entity.Version,
                    Name = new Value<string?>(null),
                },
            ],
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);

        context.ChangeTracker.Clear();
        var updated = await context.TestEntities
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == entity.Id);

        Assert.Null(updated.Name);
    }

    [Fact]
    public async Task PatchAsyncRejectsVersionConflict()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var entity = await SeedEntityAsync(context, "ABC123");

        var controller = new TestEntityPatchController(context);
        var result = await controller.PatchAsync(
            [
                new TestEntityPatch
                {
                    Id = entity.Id,
                    TenantId = entity.TenantId,
                    Version = entity.Version + 1,
                    Name = new Value<string?>("XYZ789"),
                },
            ],
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);

        context.ChangeTracker.Clear();
        var unchanged = await context.TestEntities
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == entity.Id);

        Assert.Equal("ABC123", unchanged.Name);
    }

    [Fact]
    public async Task PatchAsyncDoesNotMatchAnEntityFromAnotherTenant()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var entity = await SeedEntityAsync(context, "ABC123");

        var controller = new TestEntityPatchController(context);
        var result = await controller.PatchAsync(
            [
                new TestEntityPatch
                {
                    Id = entity.Id,
                    TenantId = Guid.NewGuid(),
                    Version = entity.Version,
                    Name = new Value<string?>("XYZ789"),
                },
            ],
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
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
