using UserService.Models;

namespace UserService.Authorization;

/// <summary>
/// Reads the tenant-scoped permissions a user holds through their membership.
/// Unlike global permission claims, these only apply inside the given tenant.
/// </summary>
public interface ITenantPermissionService
{
    /// <summary>Gets the permissions granted to <paramref name="userId"/> in <paramref name="tenantId"/>.</summary>
    Task<IReadOnlySet<string>> GetPermissionsAsync(
        Guid userId,
        TenantId tenantId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns whether <paramref name="userId"/> has <paramref name="permission"/> in <paramref name="tenantId"/>.</summary>
    Task<bool> HasPermissionAsync(
        Guid userId,
        TenantId tenantId,
        string permission,
        CancellationToken cancellationToken = default);
}
