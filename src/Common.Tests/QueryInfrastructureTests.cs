using System.Buffers.Text;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Common.Authorization;
using Common.Query;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Tests;

public sealed class QueryInfrastructureTests
{
    private sealed class SampleQuery
    {
        public string? Name { get; init; }
        public int? Limit { get; init; }
    }

    private sealed class FakeQueryTenantProvider(params object[] tenantIds) : IQueryTenantProvider
    {
        public IReadOnlyList<object> GetTopLevelTenantIds() => tenantIds;
    }

    private sealed class FakeQueryWithIncludes(object[] tenantIds, params string[] includedPermissions)
        : IQueryTenantProvider, IQueryPermissionProvider
    {
        public IReadOnlyList<object> GetTopLevelTenantIds() => tenantIds;

        public void CollectIncludedPermissions(ISet<string> permissions)
        {
            foreach (var permission in includedPermissions)
            {
                permissions.Add(permission);
            }
        }
    }

    private sealed class SelectiveChecker(HashSet<string> allowedPermissions) : ITenantPermissionChecker
    {
        public List<(object TenantId, string Permission)> Requests { get; } = [];

        public ValueTask<bool> HasPermissionAsync(
            ClaimsPrincipal user,
            object tenantId,
            string permission,
            CancellationToken cancellationToken)
        {
            Requests.Add((tenantId, permission));
            return ValueTask.FromResult(allowedPermissions.Contains(permission));
        }
    }

    private sealed class RecordingChecker(bool allowed) : ITenantPermissionChecker
    {
        public List<(object TenantId, string Permission)> Requests { get; } = [];

        public ValueTask<bool> HasPermissionAsync(
            ClaimsPrincipal user,
            object tenantId,
            string permission,
            CancellationToken cancellationToken)
        {
            Requests.Add((tenantId, permission));
            return ValueTask.FromResult(allowed);
        }
    }

    [Fact]
    public void DecoderHandlesRawJsonBase64UrlStandardBase64AndEmpty()
    {
        var json = """{"name":"alpha","limit":15}""";
        var bytes = Encoding.UTF8.GetBytes(json);

        var fromRaw = QueryPayloadDecoder.Decode<SampleQuery>(json);
        var fromBase64Url = QueryPayloadDecoder.Decode<SampleQuery>(Base64Url.EncodeToString(bytes));
        var fromBase64 = QueryPayloadDecoder.Decode<SampleQuery>(Convert.ToBase64String(bytes));
        var fromEmpty = QueryPayloadDecoder.Decode<SampleQuery>(null);

        Assert.Equal("alpha", fromRaw.Name);
        Assert.Equal(15, fromRaw.Limit);
        Assert.Equal("alpha", fromBase64Url.Name);
        Assert.Equal(15, fromBase64Url.Limit);
        Assert.Equal("alpha", fromBase64.Name);
        Assert.Equal(15, fromBase64.Limit);
        Assert.Null(fromEmpty.Name);
        Assert.Null(fromEmpty.Limit);
    }

    [Fact]
    public void DecoderRejectsInvalidPayload()
    {
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<SampleQuery>("not-valid-base64!!!"));
        Assert.Throws<JsonException>(() => QueryPayloadDecoder.Decode<SampleQuery>("{invalid"));
    }

    [Fact]
    public async Task ModelBinderBindsFromQueryParameterAndReportsErrors()
    {
        var binder = new QueryPayloadModelBinder<SampleQuery>();

        var okContext = CreateBindingContext("""{"name":"beta","limit":5}""");
        await binder.BindModelAsync(okContext);
        Assert.True(okContext.Result.IsModelSet);
        var bound = Assert.IsType<SampleQuery>(okContext.Result.Model);
        Assert.Equal("beta", bound.Name);
        Assert.Equal(5, bound.Limit);

        var badContext = CreateBindingContext("{broken");
        await binder.BindModelAsync(badContext);
        Assert.False(badContext.Result.IsModelSet);
        Assert.False(badContext.ModelState.IsValid);
    }

    [Fact]
    public void PermissionsQueryFollowsNamingConvention()
    {
        Assert.Equal("samplequery:query", Permissions.Query<SampleQuery>());
        Assert.Equal("invoice:query", Permissions.Query("Invoice"));
    }

    [Fact]
    public async Task TenantPermissionForbidsQueryWithoutTopLevelTenantWhenNotGlobal()
    {
        var checker = new RecordingChecker(allowed: true);
        var context = CreateFilterContext(checker, new FakeQueryTenantProvider(), globalPermission: false);

        var (nextCalled, result) = await ExecuteFilterAsync(context);

        Assert.False(nextCalled);
        Assert.IsType<ForbidResult>(result);
        Assert.Empty(checker.Requests);
    }

    [Fact]
    public async Task TenantPermissionAllowsQueryWithoutTopLevelTenantWhenGlobal()
    {
        var checker = new RecordingChecker(allowed: false);
        var context = CreateFilterContext(checker, new FakeQueryTenantProvider(), globalPermission: true);

        var (nextCalled, result) = await ExecuteFilterAsync(context);

        Assert.True(nextCalled);
        Assert.Null(result);
        Assert.Empty(checker.Requests);
    }

    [Fact]
    public async Task TenantPermissionChecksTopLevelTenantIdForQuery()
    {
        var tenantId = Guid.NewGuid();
        var checker = new RecordingChecker(allowed: true);
        var context = CreateFilterContext(checker, new FakeQueryTenantProvider(tenantId), globalPermission: false);

        var (nextCalled, result) = await ExecuteFilterAsync(context);

        Assert.True(nextCalled);
        Assert.Null(result);
        var request = Assert.Single(checker.Requests);
        Assert.Equal(tenantId, request.TenantId);
        Assert.Equal("widget:query", request.Permission);
    }

    [Fact]
    public async Task TenantPermissionChecksIncludedEntityPermissions()
    {
        var tenantId = Guid.NewGuid();
        var query = new FakeQueryWithIncludes([tenantId], "widgetitem:query", "widgetcategory:query");

        // Missing widgetitem:query -> Forbidden
        var partialChecker = new SelectiveChecker(["widget:query", "widgetcategory:query"]);
        var deniedContext = CreateFilterContext(partialChecker, query, globalPermission: false);
        var (deniedNext, deniedResult) = await ExecuteFilterAsync(deniedContext);
        Assert.False(deniedNext);
        Assert.IsType<ForbidResult>(deniedResult);

        // All required permissions granted -> Allowed
        var fullChecker = new SelectiveChecker(["widget:query", "widgetitem:query", "widgetcategory:query"]);
        var allowedContext = CreateFilterContext(fullChecker, query, globalPermission: false);
        var (allowedNext, allowedResult) = await ExecuteFilterAsync(allowedContext);
        Assert.True(allowedNext);
        Assert.Null(allowedResult);
        Assert.Equal(3, fullChecker.Requests.Count);
    }

    [Fact]
    public async Task TenantPermissionRequiresIncludedPermissionsEvenWhenRootIsGlobal()
    {
        var tenantId = Guid.NewGuid();
        var query = new FakeQueryWithIncludes([tenantId], "widgetitem:query");

        // Caller has global widget:query, but NOT widgetitem:query
        var checker = new SelectiveChecker([]);
        var context = CreateFilterContext(checker, query, globalPermission: true);
        var (nextCalled, result) = await ExecuteFilterAsync(context);

        Assert.False(nextCalled);
        Assert.IsType<ForbidResult>(result);
        var checkedReq = Assert.Single(checker.Requests);
        Assert.Equal("widgetitem:query", checkedReq.Permission);
    }

    private static DefaultModelBindingContext CreateBindingContext(string? q)
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().BuildServiceProvider(),
        };
        var queryCollection = q is null
            ? new QueryCollection()
            : new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["q"] = q });
        httpContext.Request.Query = queryCollection;

        return new DefaultModelBindingContext
        {
            ActionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor()),
            ModelMetadata = new EmptyModelMetadataProvider().GetMetadataForType(typeof(SampleQuery)),
            ModelName = "query",
            ModelState = new ModelStateDictionary(),
            ValueProvider = new QueryStringValueProvider(BindingSource.Query, queryCollection, System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    private static ActionExecutingContext CreateFilterContext(
        ITenantPermissionChecker checker,
        object queryArgument,
        bool globalPermission)
    {
        var services = new ServiceCollection()
            .AddSingleton<ITenantPermissionChecker>(checker)
            .BuildServiceProvider();

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()) };
        if (globalPermission)
        {
            claims.Add(new Claim(Permissions.ClaimType, "widget:query"));
        }

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test")),
        };

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(
            actionContext,
            [],
            new Dictionary<string, object?> { ["query"] = queryArgument },
            controller: new object());
    }

    private static async Task<(bool NextCalled, IActionResult? Result)> ExecuteFilterAsync(ActionExecutingContext context)
    {
        var attribute = new TenantPermissionAttribute("widget:query");
        var nextCalled = false;

        await attribute.OnActionExecutionAsync(context, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], context.Controller));
        });

        return (nextCalled, context.Result);
    }
}
