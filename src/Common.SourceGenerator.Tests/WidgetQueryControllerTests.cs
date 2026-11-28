using System.Buffers.Text;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Common.Authorization;
using Common.Query;
using Common.Serialization;
using Common.SourceGenerator.Tests.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;

namespace Common.SourceGenerator.Tests;

public sealed class WidgetQueryControllerTests
{
    [Fact]
    public void GeneratedQueryControllerRequiresAuthenticationAndQueryPermission()
    {
        Assert.NotNull(typeof(WidgetQueryController).GetCustomAttribute<AuthorizeAttribute>());

        var tenantPermission = typeof(WidgetQueryController)
            .GetCustomAttribute<TenantPermissionAttribute>();

        Assert.NotNull(tenantPermission);
        Assert.Equal(Permissions.Query<Widget>(), tenantPermission.Permission);
        Assert.Equal("TenantId", tenantPermission.TenantProperty);
    }

    [Fact]
    public void TopLevelTenantIdExtractionRespectsAndVsOr()
    {
        var tenantId = Guid.NewGuid();

        var topLevel = QueryPayloadDecoder.Decode<WidgetQuery>($$"""
            {
              "filters": {
                "tenantId": "{{tenantId}}",
                "status": "open"
              }
            }
            """);
        Assert.Equal(new object[] { tenantId }, topLevel.GetTopLevelTenantIds());

        var hiddenInOr = QueryPayloadDecoder.Decode<WidgetQuery>($$"""
            {
              "filters": {
                "or": [
                  { "tenantId": "{{tenantId}}" },
                  { "status": "open" }
                ]
              }
            }
            """);
        Assert.Empty(hiddenInOr.GetTopLevelTenantIds());
    }

    [Fact]
    public void InvalidFiltersAndOrderByAreRejectedAtParseTime()
    {
        // Unknown field
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"filters": {"unknownField": "x"}}"""));

        // Disallowed operator on Status (Contains not in [DbQueryOps])
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"filters": {"status__contains": "op"}}"""));

        // Bare null on field without Op.IsNull
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"filters": {"status": null}}"""));

        // Ordering on field without [DbOrder]
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"orderBy": ["status asc"]}"""));

        // Invalid orderBy direction
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"orderBy": ["total sideways"]}"""));

        // Between requires 2 elements
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<WidgetQuery>(
            """{"filters": {"total__between": [100]}}"""));
    }

    [Fact]
    public async Task QueryAsyncFiltersProjectsOrdersAndPaginatesAgainstPostgres()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var w1 = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            TenantId = tenantA,
            Status = "open",
            Name = "Alpha Box",
            Total = 150m,
            Vip = false,
            Tags = ["standard"],
            DeletedAt = null,
            CreatedAt = t0.AddHours(1),
        };
        var w2 = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            TenantId = tenantA,
            Status = "paid",
            Name = null,
            Total = 900m,
            Vip = true,
            Tags = ["gift", "rush"],
            DeletedAt = null,
            CreatedAt = t0.AddHours(2),
        };
        var w3 = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000003"),
            TenantId = tenantA,
            Status = "paid",
            Name = "alpha prime",
            Total = 900m,
            Vip = false,
            Tags = ["bulk"],
            DeletedAt = t0.AddDays(1),
            CreatedAt = t0.AddHours(3),
        };
        var w4 = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000004"),
            TenantId = tenantB,
            Status = "open",
            Name = "Other Tenant",
            Total = 250m,
            Vip = true,
            Tags = ["gift"],
            DeletedAt = null,
            CreatedAt = t0.AddHours(4),
        };

        context.Widgets.AddRange(w1, w2, w3, w4);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var controller = new WidgetQueryController(context);

        // Complex query matching the user's example shape, decoded from Base64Url
        var json = $$"""
            {
              "select": ["id", "status", "name", "total"],
              "filters": {
                "tenantId": "{{tenantA}}",
                "status__any": ["open", "paid"],
                "deletedAt": null,
                "or": [
                  { "total__between": [100, 500] },
                  { "and": [ { "vip": true }, { "tags__contains": "gift" } ] }
                ]
              },
              "orderBy": ["total desc", "name asc"],
              "limit": 10,
              "offset": 0
            }
            """;

        var encoded = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));
        var query = QueryPayloadDecoder.Decode<WidgetQuery>(encoded);

        var actionResult = await controller.QueryAsync(query, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(actionResult);
        var rows = Assert.IsAssignableFrom<List<WidgetProjection>>(ok.Value);

        Assert.Equal(2, rows.Count);
        Assert.Equal(w2.Id, Assert.IsType<Value<Guid>>(rows[0].Id.Value).Content);
        Assert.Equal(w1.Id, Assert.IsType<Value<Guid>>(rows[1].Id.Value).Content);

        // Verify JSON serialization omits unselected fields and preserves selected SQL NULL
        var serialized = JsonSerializer.Serialize(rows, CommonJsonOptions.Default);
        using var doc = JsonDocument.Parse(serialized);
        var first = doc.RootElement[0];
        Assert.True(first.TryGetProperty("id", out _));
        Assert.True(first.TryGetProperty("status", out _));
        Assert.True(first.TryGetProperty("name", out var nameProp));
        Assert.Equal(JsonValueKind.Null, nameProp.ValueKind);
        Assert.True(first.TryGetProperty("total", out _));
        Assert.False(first.TryGetProperty("vip", out _));
        Assert.False(first.TryGetProperty("tags", out _));
    }

    [Fact]
    public async Task QueryAsyncSupportsStringOpsTieBreakerAndMaxLimit()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var tenant = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000020");

        context.Widgets.AddRange(
            new Widget { Id = id2, TenantId = tenant, Status = "open", Name = "Beta-Two", Total = 50m, CreatedAt = t0 },
            new Widget { Id = id1, TenantId = tenant, Status = "open", Name = "beta-one", Total = 50m, CreatedAt = t0 });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var controller = new WidgetQueryController(context);

        // ILike + tied Total -> PK tie-breaker orders id1 before id2
        var query = QueryPayloadDecoder.Decode<WidgetQuery>($$"""
            {
              "filters": {
                "tenantId": "{{tenant}}",
                "name__iLike": "beta-%"
              },
              "orderBy": ["total asc"]
            }
            """);

        var ok = Assert.IsType<OkObjectResult>(await controller.QueryAsync(query, CancellationToken.None));
        var rows = Assert.IsAssignableFrom<List<WidgetProjection>>(ok.Value);
        Assert.Equal(2, rows.Count);
        Assert.Equal(id1, Assert.IsType<Value<Guid>>(rows[0].Id.Value).Content);
        Assert.Equal(id2, Assert.IsType<Value<Guid>>(rows[1].Id.Value).Content);

        // Omitted select populates all scalar columns
        Assert.IsType<Value<string>>(rows[0].Status.Value);
        Assert.IsType<Value<decimal>>(rows[0].Total.Value);

        // Limit exceeding MaxLimit (25) returns BadRequest
        var overLimit = await controller.QueryAsync(new WidgetQuery { Limit = 26 }, CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(overLimit);
    }

    [Fact]
    public void IncludeCollectsPermissionsAndValidatesDepthAndNestedLimits()
    {
        var query = QueryPayloadDecoder.Decode<WidgetQuery>("""
            {
              "select": ["id"],
              "include": {
                "category": { "select": ["title"] },
                "items": { "select": ["id", "amount"], "limit": 5 }
              }
            }
            """);

        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        query.CollectIncludedPermissions(permissions);
        Assert.Contains("widgetcategory:query", permissions);
        Assert.Contains("widgetitem:query", permissions);
        Assert.False(query.ExceedsLimit(25));

        // Nested limit > MaxLimit
        var overNested = QueryPayloadDecoder.Decode<WidgetQuery>("""
            {
              "include": {
                "items": { "limit": 26 }
              }
            }
            """);
        Assert.True(overNested.ExceedsLimit(25));

        // Include depth > QueryDefaults.MaxIncludeDepth (3):
        // Widget -> Category (1) -> Widgets (2) -> Category (3) -> Widgets (4)
        var tooDeep = QueryPayloadDecoder.Decode<WidgetQuery>("""
            {
              "include": {
                "category": {
                  "include": {
                    "widgets": {
                      "include": {
                        "category": {
                          "include": {
                            "widgets": { "select": ["id"] }
                          }
                        }
                      }
                    }
                  }
                }
              }
            }
            """);
        var errors = tooDeep.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(tooDeep)).ToList();
        Assert.Contains(errors, e => e.ErrorMessage?.Contains("Include depth", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task QueryAsyncIncludesReferenceAndFilteredCollectionAgainstPostgres()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var tenant = Guid.NewGuid();
        var t0 = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

        var cat = new WidgetCategory { Id = Guid.NewGuid(), Title = "Hardware" };
        var wWithCat = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000101"),
            TenantId = tenant,
            Status = "open",
            Name = "First",
            Total = 500m,
            CreatedAt = t0,
            CategoryId = cat.Id,
            Items =
            [
                new WidgetItem { Id = Guid.Parse("00000000-0000-0000-0000-000000001001"), WidgetId = Guid.Parse("00000000-0000-0000-0000-000000000101"), Label = "Bolt", Amount = 10m },
                new WidgetItem { Id = Guid.Parse("00000000-0000-0000-0000-000000001002"), WidgetId = Guid.Parse("00000000-0000-0000-0000-000000000101"), Label = "Nut", Amount = 250m },
                new WidgetItem { Id = Guid.Parse("00000000-0000-0000-0000-000000001003"), WidgetId = Guid.Parse("00000000-0000-0000-0000-000000000101"), Label = "Gear", Amount = 150m },
            ],
        };
        var wNoCat = new Widget
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000102"),
            TenantId = tenant,
            Status = "open",
            Name = "Second",
            Total = 100m,
            CreatedAt = t0.AddHours(1),
            CategoryId = null,
            Items = [],
        };

        context.WidgetCategories.Add(cat);
        context.Widgets.AddRange(wWithCat, wNoCat);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var controller = new WidgetQueryController(context);
        var query = QueryPayloadDecoder.Decode<WidgetQuery>($$"""
            {
              "select": ["id", "name"],
              "include": {
                "category": { "select": ["title"] },
                "items": {
                  "select": ["label", "amount"],
                  "filters": { "amount__gte": 100 },
                  "orderBy": ["amount desc"],
                  "limit": 1
                }
              },
              "filters": { "tenantId": "{{tenant}}" },
              "orderBy": ["name asc"]
            }
            """);

        var ok = Assert.IsType<OkObjectResult>(await controller.QueryAsync(query, CancellationToken.None));
        var rows = Assert.IsAssignableFrom<List<WidgetProjection>>(ok.Value);
        Assert.Equal(2, rows.Count);

        var serialized = JsonSerializer.Serialize(rows, CommonJsonOptions.Default);
        using var doc = JsonDocument.Parse(serialized);

        var first = doc.RootElement[0];
        Assert.Equal("First", first.GetProperty("name").GetString());
        Assert.Equal("Hardware", first.GetProperty("category").GetProperty("title").GetString());
        Assert.False(first.GetProperty("category").TryGetProperty("id", out _));
        var firstItems = first.GetProperty("items");
        Assert.Equal(1, firstItems.GetArrayLength());
        Assert.Equal("Nut", firstItems[0].GetProperty("label").GetString());
        Assert.Equal(250m, firstItems[0].GetProperty("amount").GetDecimal());
        Assert.False(firstItems[0].TryGetProperty("id", out _));

        var second = doc.RootElement[1];
        Assert.Equal("Second", second.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, second.GetProperty("category").ValueKind);
        Assert.Equal(0, second.GetProperty("items").GetArrayLength());
    }

    private static async Task<TestDbContextScope> CreateContextAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0))
            .Options;

        var context = new TestDbContext(options);
        await context.Database.EnsureCreatedAsync();

        return new TestDbContextScope(dataSource, context);
    }

    private sealed class TestDbContextScope(
        NpgsqlDataSource dataSource,
        TestDbContext context) : IAsyncDisposable
    {
        public TestDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await dataSource.DisposeAsync();
        }
    }
}
