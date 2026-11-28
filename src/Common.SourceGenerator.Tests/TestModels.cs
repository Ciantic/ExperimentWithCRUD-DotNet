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

    public DbSet<Widget> Widgets => Set<Widget>();

    public DbSet<WidgetCategory> WidgetCategories => Set<WidgetCategory>();

    public DbSet<WidgetItem> WidgetItems => Set<WidgetItem>();
}

[DbQueryable]
[QueryableEndpoint(typeof(TestDbContext), "api/widgets", DefaultLimit = 10, MaxLimit = 25)]
public sealed record Widget
{
    [Key]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required Guid Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required Guid TenantId { get; init; }

    [DbQueryOps(Op.Eq, Op.Neq, Op.Any, Op.NotAny)]
    public required string Status { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.Contains, Op.StartsWith, Op.EndsWith, Op.Like, Op.ILike, Op.IsNull)]
    public string? Name { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte, Op.Between)]
    public decimal Total { get; init; }

    [DbQueryOps(Op.Eq)]
    public bool Vip { get; init; }

    [DbQueryOps(Op.Contains)]
    public List<string> Tags { get; init; } = [];

    [DbQueryOps(Op.IsNull)]
    public DateTimeOffset? DeletedAt { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required DateTimeOffset CreatedAt { get; init; }

    public Guid? CategoryId { get; init; }

    [DbInclude]
    public WidgetCategory? Category { get; init; }

    [DbInclude]
    public List<WidgetItem> Items { get; init; } = [];
}

[DbQueryable]
public sealed record WidgetCategory
{
    [Key]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required Guid Id { get; init; }

    public required string Title { get; init; }

    [DbInclude]
    public List<Widget> Widgets { get; init; } = [];
}

[DbQueryable]
public sealed record WidgetItem
{
    [Key]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required Guid Id { get; init; }

    public required Guid WidgetId { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.ILike)]
    public required string Label { get; init; }

    [DbOrder]
    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte, Op.Between)]
    public decimal Amount { get; init; }
}
