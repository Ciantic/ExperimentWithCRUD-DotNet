using Microsoft.AspNetCore.Identity;

namespace UserService.Models;

/// <summary>Application role. Maps to the Identity roles table.</summary>
public sealed class Role : IdentityRole<Guid>
{
}
