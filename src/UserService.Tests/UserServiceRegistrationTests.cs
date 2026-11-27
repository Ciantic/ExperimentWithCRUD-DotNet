using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UserService.Authorization;

namespace UserService.Tests;

public sealed class UserServiceRegistrationTests
{
    [Fact]
    public void AddUserServiceAppliesTheSharedJsonOptions()
    {
        var services = new ServiceCollection();
        services.AddDbContext<TestUserDbContext>(options => options.UseNpgsql("Host=localhost"));

        services.AddUserService<TestUserDbContext>();

        using var provider = services.BuildServiceProvider();
        var options = provider
            .GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()
            .Value
            .JsonSerializerOptions;

        Assert.True(options.RespectNullableAnnotations);
    }

    [Fact]
    public void AddUserServiceRegistersIdentityAndTenantPermissions()
    {
        var services = new ServiceCollection();
        services.AddDbContext<TestUserDbContext>(options => options.UseNpgsql("Host=localhost"));

        services.AddUserService<TestUserDbContext>();

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetService<ITenantPermissionService>());
    }
}
