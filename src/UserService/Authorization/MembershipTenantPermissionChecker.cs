using System.Security.Claims;
using Common.Authorization;
using UserService.Models;

namespace UserService.Authorization;

/// <summary>
/// Answers <see cref="ITenantPermissionChecker"/> from <see cref="Membership.Permissions"/>
/// so <c>[TenantPermission]</c> can authorize generated endpoints without
/// knowing how tenants are stored.
/// </summary>
public sealed class MembershipTenantPermissionChecker(ITenantPermissionService permissions)
    : ITenantPermissionChecker
{
    public async ValueTask<bool> HasPermissionAsync(
        ClaimsPrincipal user,
        object tenantId,
        string permission,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(tenantId);

        var userId = GetUserId(user);
        if (userId is null)
        {
            return false;
        }

        return await permissions
            .HasPermissionAsync(userId.Value, ToTenantId(tenantId), permission, cancellationToken)
            .ConfigureAwait(false);
    }

    private static Guid? GetUserId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;

    private static TenantId ToTenantId(object tenantId) => tenantId switch
    {
        TenantId id => id,
        Guid value => new TenantId(value),
        _ => throw new InvalidOperationException(
            "Cannot map tenant id of type '" + tenantId.GetType() + "' to " + nameof(TenantId) + "."),
    };
}
