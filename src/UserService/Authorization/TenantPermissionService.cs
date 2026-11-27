using Microsoft.EntityFrameworkCore;
using UserService.Models;

namespace UserService.Authorization;

/// <summary>
/// Queries <see cref="Membership.Permissions"/> for a user in a tenant.
/// </summary>
/// <typeparam name="TContext">The host context that maps the user model.</typeparam>
public sealed class TenantPermissionService<TContext>(TContext context) : ITenantPermissionService
    where TContext : UserDbContext
{
    public async Task<IReadOnlySet<string>> GetPermissionsAsync(
        Guid userId,
        TenantId tenantId,
        CancellationToken cancellationToken = default)
    {
        var granted = await context.Memberships
            .AsNoTracking()
            .Where(membership => membership.UserId == userId && membership.TenantId == tenantId)
            .Select(membership => membership.Permissions)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return granted is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(granted, StringComparer.OrdinalIgnoreCase);
    }

    public Task<bool> HasPermissionAsync(
        Guid userId,
        TenantId tenantId,
        string permission,
        CancellationToken cancellationToken = default)
    {
        var normalized = Common.Authorization.Permissions.Normalize(permission);

        return context.Memberships
            .AsNoTracking()
            .AnyAsync(
                membership => membership.UserId == userId
                    && membership.TenantId == tenantId
                    && membership.Permissions.Contains(normalized),
                cancellationToken);
    }
}
