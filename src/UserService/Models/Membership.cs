using Common.Attributes;
using Microsoft.EntityFrameworkCore;

namespace UserService.Models;

/// <summary>
/// Links a user to a tenant. A user can belong to many tenants, and a tenant
/// can have many users.
/// </summary>
[PrimaryKey(nameof(UserId), nameof(TenantId))]
[DbInsertable]
public sealed record Membership
{
    [DbQueryOps(Op.Eq, Op.Any)]
    public required Guid UserId { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    /// <summary>
    /// Permissions this membership grants inside <see cref="TenantId"/>. Values
    /// use the same <c>{entity}:{action}</c> form as global permissions, for
    /// example <c>invoice:patch</c>, but only apply to this tenant.
    /// </summary>
    public List<string> Permissions { get; init; } = [];

    public User? User { get; init; }

    public Tenant? Tenant { get; init; }

    /// <summary>Returns whether this membership grants the given permission.</summary>
    public bool HasPermission(string permission) =>
        Permissions.Contains(
            Common.Authorization.Permissions.Normalize(permission),
            StringComparer.OrdinalIgnoreCase);
}
