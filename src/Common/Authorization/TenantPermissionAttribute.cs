using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Common.Query;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Authorization;

/// <summary>
/// Authorizes an action against a permission for every tenant in the bound
/// request body. A global <see cref="Permissions.ClaimType"/> claim grants the
/// permission in all tenants; otherwise the caller's membership must grant it
/// in each tenant the request touches.
/// </summary>
/// <remarks>
/// Runs as an action filter so it sees the already-bound arguments: the
/// generated PATCH/POST handlers do not need to check anything themselves. The
/// tenant is read from <see cref="TenantProperty"/> on each body item, which is
/// the property the entity marks with <c>[DbTenant]</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class TenantPermissionAttribute(string permission) : Attribute, IAsyncActionFilter
{
    private readonly ConcurrentDictionary<Type, PropertyInfo?> tenantProperties = new();

    /// <summary>The permission to require, for example <c>invoice:patch</c>.</summary>
    public string Permission { get; } = permission;

    /// <summary>The name of the tenant property on each body item.</summary>
    public string TenantProperty { get; set; } = "TenantId";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);

        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        var requiredPermissions = GetRequiredPermissions(context.ActionArguments);
        var missingGlobalPermissions = new List<string>();
        foreach (var requiredPermission in requiredPermissions)
        {
            if (!user.HasPermission(requiredPermission))
            {
                missingGlobalPermissions.Add(requiredPermission);
            }
        }

        // Global permissions apply in every tenant, so no lookup is needed when all are granted.
        if (missingGlobalPermissions.Count == 0)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var checker = context.HttpContext.RequestServices.GetService<ITenantPermissionChecker>()
            ?? throw new InvalidOperationException(
                "Tenant-scoped permissions are not configured. Register an "
                + nameof(ITenantPermissionChecker)
                + " implementation, for example with AddUserService<TContext>(), or grant the user the global '"
                + missingGlobalPermissions[0]
                + "' permission.");

        if (!TryGetTenantIds(context.ActionArguments, out var tenantIds))
        {
            context.Result = new ForbidResult();
            return;
        }

        foreach (var tenantId in tenantIds)
        {
            foreach (var requiredPermission in missingGlobalPermissions)
            {
                var allowed = await checker
                    .HasPermissionAsync(user, tenantId, requiredPermission, context.HttpContext.RequestAborted)
                    .ConfigureAwait(false);

                if (!allowed)
                {
                    context.Result = new ForbidResult();
                    return;
                }
            }
        }

        await next().ConfigureAwait(false);
    }

    private HashSet<string> GetRequiredPermissions(IDictionary<string, object?> arguments)
    {
        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Permission };

        foreach (var argument in arguments.Values)
        {
            if (argument is IQueryPermissionProvider permissionProvider)
            {
                permissionProvider.CollectIncludedPermissions(permissions);
            }
        }

        return permissions;
    }

    private bool TryGetTenantIds(IDictionary<string, object?> arguments, out List<object> tenantIds)
    {
        tenantIds = [];
        var seen = new HashSet<object>();

        foreach (var argument in arguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            if (argument is IQueryTenantProvider queryTenantProvider)
            {
                var queryTenantIds = queryTenantProvider.GetTopLevelTenantIds();
                if (queryTenantIds.Count == 0)
                {
                    return false;
                }

                foreach (var queryTenantId in queryTenantIds)
                {
                    if (seen.Add(queryTenantId))
                    {
                        tenantIds.Add(queryTenantId);
                    }
                }

                continue;
            }

            if (!IsBodyArgument(argument))
            {
                continue;
            }

            foreach (var item in Enumerate(argument))
            {
                if (item is null)
                {
                    continue;
                }

                var property = GetTenantProperty(item.GetType())
                    ?? throw new InvalidOperationException(
                        "Type '" + item.GetType() + "' has no '" + TenantProperty
                        + "' property required by [TenantPermission].");

                if (property.GetValue(item) is { } tenantId && seen.Add(tenantId))
                {
                    tenantIds.Add(tenantId);
                }
            }
        }

        return true;
    }

    private static IEnumerable<object?> Enumerate(object argument) =>
        argument is string or not IEnumerable
            ? [argument]
            : ((IEnumerable)argument).Cast<object?>();

    // Parameters such as CancellationToken are bound as action arguments too;
    // only collections and complex objects can carry a tenant.
    private static bool IsBodyArgument(object argument) =>
        argument is not string && (argument is IEnumerable || argument.GetType().IsClass);

    private PropertyInfo? GetTenantProperty(Type type) =>
        tenantProperties.GetOrAdd(type, static (type, name) => type.GetProperty(name), TenantProperty);
}
