namespace UserService.Models;

/// <summary>
/// Links a user to a tenant. A user can belong to many tenants, and a tenant
/// can have many users.
/// </summary>
public sealed record Membership
{
    public required Guid UserId { get; init; }

    public required TenantId TenantId { get; init; }

    public User? User { get; init; }

    public Tenant? Tenant { get; init; }
}
