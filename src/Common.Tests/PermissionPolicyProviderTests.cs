using Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Common.Tests;

public sealed class PermissionPolicyProviderTests
{
    [Fact]
    public async Task PermissionPolicyRequiresAnAuthenticatedUserWithTheClaim()
    {
        var provider = CreateProvider();
        var policy = await provider.GetPolicyAsync("invoice:patch");

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, requirement => requirement is DenyAnonymousAuthorizationRequirement);

        var claim = Assert.Single(policy.Requirements.OfType<ClaimsAuthorizationRequirement>());
        Assert.Equal(Permissions.ClaimType, claim.ClaimType);
        Assert.NotNull(claim.AllowedValues);
        Assert.Contains("invoice:patch", claim.AllowedValues);
    }

    [Fact]
    public async Task PermissionNamesAreNormalized()
    {
        var provider = CreateProvider();
        var policy = await provider.GetPolicyAsync("Invoice:Patch");

        var claim = Assert.Single(policy!.Requirements.OfType<ClaimsAuthorizationRequirement>());
        Assert.Contains("invoice:patch", claim.AllowedValues!);
    }

    [Fact]
    public async Task ExplicitlyRegisteredPoliciesTakePrecedence()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("invoice:patch", policy => policy.RequireRole("Admin"));
        var provider = new PermissionPolicyProvider(Options.Create(options));

        var policy = await provider.GetPolicyAsync("invoice:patch");

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, requirement => requirement is RolesAuthorizationRequirement);
        Assert.DoesNotContain(policy.Requirements, requirement => requirement is ClaimsAuthorizationRequirement);
    }

    [Fact]
    public async Task UnknownNonPermissionPolicyIsNotInvented()
    {
        var provider = CreateProvider();

        Assert.Null(await provider.GetPolicyAsync("Admin"));
        Assert.Null(await provider.GetPolicyAsync(":patch"));
        Assert.Null(await provider.GetPolicyAsync("invoice:"));
    }

    [Fact]
    public void AddPermissionAuthorizationRegistersThePermissionPolicyProvider()
    {
        var services = new ServiceCollection();
        services.AddAuthorization();
        services.AddPermissionAuthorization();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<PermissionPolicyProvider>(
            provider.GetRequiredService<IAuthorizationPolicyProvider>());
    }

    private static PermissionPolicyProvider CreateProvider() =>
        new(Options.Create(new AuthorizationOptions()));
}
