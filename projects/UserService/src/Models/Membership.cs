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
    public required Guid UserId { get; init; }

    [DbTenant]
    public required TenantId TenantId { get; init; }

    public User? User { get; init; }

    public Tenant? Tenant { get; init; }
}
