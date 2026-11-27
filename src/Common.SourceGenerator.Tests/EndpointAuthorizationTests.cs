using Common.Authorization;
using Common.SourceGenerator.Tests.Controllers;
using Microsoft.AspNetCore.Authorization;
using System.Reflection;

namespace Common.SourceGenerator.Tests;

public sealed class EndpointAuthorizationTests
{
    [Fact]
    public void GeneratedPatchControllerRequiresAuthenticationAndThePatchPermission()
    {
        Assert.NotNull(typeof(TestEntityPatchController).GetCustomAttribute<AuthorizeAttribute>());

        var tenantPermission = typeof(TestEntityPatchController)
            .GetCustomAttribute<TenantPermissionAttribute>();

        Assert.NotNull(tenantPermission);
        Assert.Equal(Permissions.Patch<TestEntity>(), tenantPermission.Permission);
        Assert.Equal("TenantId", tenantPermission.TenantProperty);
    }

    [Fact]
    public void GeneratedInsertControllerRequiresAuthenticationAndTheInsertPermission()
    {
        Assert.NotNull(typeof(TestEntityInsertController).GetCustomAttribute<AuthorizeAttribute>());

        var tenantPermission = typeof(TestEntityInsertController)
            .GetCustomAttribute<TenantPermissionAttribute>();

        Assert.NotNull(tenantPermission);
        Assert.Equal(Permissions.Insert<TestEntity>(), tenantPermission.Permission);
        Assert.Equal("TenantId", tenantPermission.TenantProperty);
    }
}
