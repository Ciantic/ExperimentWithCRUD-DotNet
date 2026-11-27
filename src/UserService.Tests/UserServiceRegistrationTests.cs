using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UserService.Authorization;

namespace UserService.Tests;

public sealed class UserServiceRegistrationTests
{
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
