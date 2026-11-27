using Common.Authorization;
using Common.SourceGenerator.Tests.Controllers;
using Microsoft.AspNetCore.Authorization;
using System.Reflection;

namespace Common.SourceGenerator.Tests;

public sealed class EndpointAuthorizationTests
{
    [Fact]
    public void GeneratedPatchControllerRequiresThePatchPermission()
    {
        var authorize = typeof(TestEntityPatchController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(Permissions.Patch<TestEntity>(), authorize.Policy);
    }

    [Fact]
    public void GeneratedInsertControllerRequiresTheInsertPermission()
    {
        var authorize = typeof(TestEntityInsertController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(Permissions.Insert<TestEntity>(), authorize.Policy);
    }
}
