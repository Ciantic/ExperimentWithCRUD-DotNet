using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Common.Authorization;
using Common.Serialization;
using UserService;
using UserService.Authentication;
using UserService.Authorization;
using UserService.Controllers;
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
            .AddSignInManager()
            .AddEntityFrameworkStores<TContext>();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies(cookies =>
            {
                cookies.ApplicationCookie?.Configure(options =>
                {
                    options.Events.OnRedirectToLogin = context =>
                    {
                        context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    };
                    options.Events.OnRedirectToAccessDenied = context =>
                    {
                        context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden;
                        return Task.CompletedTask;
                    };
                });
            });

        // The generated Insert contracts for the user model rely on the shared serializer policy.
        services.AddCommonJson();

        // The host owns AddControllers(); the module only contributes its assembly so
        // UserController is discovered when the host maps controllers.
        services
            .AddMvcCore()
            .ConfigureApplicationPartManager(parts =>
                parts.ApplicationParts.Add(new AssemblyPart(typeof(UserController).Assembly)));

        services.TryAddScoped<UserDbContext>(sp => sp.GetRequiredService<TContext>());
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

        const string policyScheme = "DevUserOrCookie";

        services
            .AddAuthentication(policyScheme)
            .AddPolicyScheme(policyScheme, policyScheme, options =>
            {
                options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(DevUserAuthenticationHandler.UserHeader)
                        ? DevUserAuthenticationHandler.SchemeName
                        : IdentityConstants.ApplicationScheme;
            })
            .AddScheme<AuthenticationSchemeOptions, DevUserAuthenticationHandler>(
                DevUserAuthenticationHandler.SchemeName,
                static _ => { });

        return services;
    }
}
