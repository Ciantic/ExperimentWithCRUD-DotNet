using System.Security.Claims;

namespace Common.Authorization;

/// <summary>Permission helpers for <see cref="ClaimsPrincipal"/>.</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>Returns whether the principal carries the given global permission claim.</summary>
    public static bool HasPermission(this ClaimsPrincipal principal, string permission)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return principal.HasClaim(Permissions.ClaimType, Permissions.Normalize(permission));
    }
}
