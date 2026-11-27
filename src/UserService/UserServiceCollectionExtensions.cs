using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Common.Authorization;
using Common.Serialization;
using UserService;
using UserService.Authentication;
using UserService.Authorization;
using UserService.Models;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the user/identity services that ship with <c>UserService</c>.</summary>
public static class UserServiceCollectionExtensions
{
    /// <summary>
    /// Adds ASP.NET Core Identity for <see cref="User"/> and <see cref="Role"/>,
    /// using the host's context for storage. The host still owns authentication
    /// and the permission claims it puts on a user.
    /// </summary>
    public static IServiceCollection AddUserService<TContext>(this IServiceCollection services)
        where TContext : UserDbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddIdentityCore<User>()
            .AddRoles<Role>()
            .AddEntityFrameworkStores<TContext>();

        // The generated Insert contracts for the user model rely on the shared serializer policy.
        services.AddCommonJson();

        services.TryAddScoped<ITenantPermissionService, TenantPermissionService<TContext>>();
        services.TryAddScoped<ITenantPermissionChecker, MembershipTenantPermissionChecker>();

        return services;
    }

    /// <summary>
    /// Adds development-only authentication: the request identifies a seeded
    /// user with the <c>X-User</c> header (user name or id). Requires
    /// <see cref="AddUserService{TContext}"/>.
    /// </summary>
    public static IServiceCollection AddDevelopmentUserAuthentication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddAuthentication(DevUserAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, DevUserAuthenticationHandler>(
                DevUserAuthenticationHandler.SchemeName,
                static _ => { });

        return services;
    }
}
