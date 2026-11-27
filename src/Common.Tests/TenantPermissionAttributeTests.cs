using Common.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;

namespace Common.Tests;

public sealed class TenantPermissionAttributeTests
{
    [Fact]
    public async Task GlobalClaimSkipsTheTenantLookup()
    {
        var checker = new RecordingChecker(allowed: false);
        var context = CreateContext(checker, Tenants(Guid.NewGuid()), globalPermission: true);

        var (nextCalled, result) = await ExecuteAsync(context);

        Assert.True(nextCalled);
        Assert.Null(result);
        Assert.Empty(checker.Requests);
    }

    [Fact]
    public async Task MembershipPermissionIsCheckedOncePerDistinctTenant()
    {
        var tenant = Guid.NewGuid();
        var checker = new RecordingChecker(allowed: true);
        var context = CreateContext(checker, Tenants(tenant, tenant, Guid.NewGuid()));

        var (nextCalled, result) = await ExecuteAsync(context);

        Assert.True(nextCalled);
        Assert.Null(result);
        Assert.Equal(2, checker.Requests.Count);
        Assert.All(checker.Requests, request => Assert.Equal("invoice:patch", request.Permission));
    }

    [Fact]
    public async Task MissingTenantPermissionForbidsTheRequest()
    {
        var checker = new RecordingChecker(allowed: false);
        var context = CreateContext(checker, Tenants(Guid.NewGuid()));

        var (nextCalled, result) = await ExecuteAsync(context);

        Assert.False(nextCalled);
        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task EmptyBodyIsLeftToTheHandler()
    {
        var checker = new RecordingChecker(allowed: false);
        var context = CreateContext(checker, Tenants());

        var (nextCalled, result) = await ExecuteAsync(context);

        Assert.True(nextCalled);
        Assert.Null(result);
        Assert.Empty(checker.Requests);
    }

    [Fact]
    public async Task AnonymousRequestIsDenied()
    {
        var checker = new RecordingChecker(allowed: true);
        var context = CreateContext(checker, Tenants(Guid.NewGuid()));
        context.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var (nextCalled, result) = await ExecuteAsync(context);

        Assert.False(nextCalled);
        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task MissingCheckerFailsWhenNoGlobalClaimIsPresent()
    {
        var context = CreateContext(checker: null, Tenants(Guid.NewGuid()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteAsync(context));
    }

    private static async Task<(bool NextCalled, IActionResult? Result)> ExecuteAsync(
        ActionExecutingContext context)
    {
        var nextCalled = false;
        ActionExecutionDelegate next = () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(context, [], controller: null!));
        };

        await new TenantPermissionAttribute("invoice:patch").OnActionExecutionAsync(context, next);
        return (nextCalled, context.Result as IActionResult);
    }

    private static ActionExecutingContext CreateContext(
        ITenantPermissionChecker? checker,
        Guid[] tenants,
        bool globalPermission = false)
    {
        var services = new ServiceCollection();
        if (checker is not null)
        {
            services.AddSingleton(checker);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
        };

        if (globalPermission)
        {
            claims.Add(new Claim(Permissions.ClaimType, "invoice:patch"));
        }

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test")),
            RequestServices = services.BuildServiceProvider(),
        };

        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(
            actionContext,
            [],
            new Dictionary<string, object?>(),
            controller: null!);
        context.ActionArguments["patches"] = tenants
            .Select(tenant => new Patch { TenantId = tenant })
            .ToArray();

        // Bound alongside the body by MVC; must not be treated as a tenant carrier.
        context.ActionArguments["cancellationToken"] = CancellationToken.None;

        return context;
    }

    private static Guid[] Tenants(params Guid[] tenants) => tenants;

    private sealed record Patch
    {
        public required Guid TenantId { get; init; }
    }

    private sealed class RecordingChecker(bool allowed) : ITenantPermissionChecker
    {
        public List<(object TenantId, string Permission)> Requests { get; } = [];

        public ValueTask<bool> HasPermissionAsync(
            ClaimsPrincipal user,
            object tenantId,
            string permission,
            CancellationToken cancellationToken = default)
        {
            Requests.Add((tenantId, permission));
            return ValueTask.FromResult(allowed);
        }
    }
}
