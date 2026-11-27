using Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers permission-based authorization.</summary>
public static class PermissionServiceCollectionExtensions
{
    /// <summary>
    /// Adds authorization with a policy provider that maps <c>{entity}:{action}</c>
    /// policy names to a <c>permission</c> claim. The host still owns
    /// authentication and decides which permission claims a user receives.
    /// </summary>
    public static IServiceCollection AddPermissionAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAuthorization();
        services.Replace(ServiceDescriptor.Singleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>());

        return services;
    }
}
