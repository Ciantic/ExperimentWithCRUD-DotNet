using Microsoft.AspNetCore.Identity;

namespace UserService.Models;

/// <summary>Application user. Maps to the Identity users table.</summary>
public sealed class User : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    public TenantId TenantId { get; set; }

    public Tenant? Tenant { get; set; }
}
