using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Common.Authorization;

/// <summary>
/// Turns <c>{entity}:{action}</c> policy names into claim requirements without
/// registering a policy for every entity. Explicitly registered policies take
/// precedence.
/// </summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider fallback = new(options);

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => fallback.GetFallbackPolicyAsync();

    public async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        var registered = await fallback.GetPolicyAsync(policyName).ConfigureAwait(false);
        if (registered is not null)
        {
            return registered;
        }

        if (!Permissions.IsPermissionName(policyName))
        {
            return null;
        }

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireClaim(Permissions.ClaimType, Permissions.Normalize(policyName))
            .Build();
    }
}
