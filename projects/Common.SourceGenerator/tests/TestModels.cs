using Common.Attributes;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace Common.SourceGenerator.Tests;

[DbPatchable]
[DbInsertable]
[PatchableEndpoint(typeof(TestDbContext), "api/test-entities")]
[InsertableEndpoint(typeof(TestDbContext), "api/test-entities")]
public sealed record TestEntity
{
    [Key]
    public required Guid Id { get; init; }

    [DbTenant]
    public required Guid TenantId { get; init; }

    [DbVersion]
    public long Version { get; init; }

    [DbCreatedAt]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    public required DateTimeOffset UpdatedAt { get; init; }

    [RegularExpression(@"^[A-Za-z0-9]+$")]
    public string? Name { get; init; }

    public int? Quantity { get; init; }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
{
    public DbSet<TestEntity> TestEntities => Set<TestEntity>();
}
