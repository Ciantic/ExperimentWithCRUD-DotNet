namespace Common.Authorization;

/// <summary>
/// Checks tenant-scoped permissions. Implemented by the service that owns the
/// user/tenant model (for example <c>UserService</c>) and consumed by
/// <see cref="TenantPermissionAttribute"/> so generated controllers need no
/// knowledge of how memberships are stored.
/// </summary>
public interface ITenantPermissionChecker
{
    /// <summary>
    /// Returns whether <paramref name="user"/> holds <paramref name="permission"/>
    /// inside the tenant identified by <paramref name="tenantId"/>. The tenant
    /// value is the strongly typed tenant id declared by the entity, boxed.
    /// </summary>
    ValueTask<bool> HasPermissionAsync(
        System.Security.Claims.ClaimsPrincipal user,
        object tenantId,
        string permission,
        CancellationToken cancellationToken = default);
}
