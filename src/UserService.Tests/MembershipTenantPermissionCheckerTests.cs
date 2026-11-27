using Common.Authorization;
using System.Security.Claims;
using UserService.Authorization;
using UserService.Models;

namespace UserService.Tests;

public sealed class MembershipTenantPermissionCheckerTests
{
    [Fact]
    public async Task GrantsPermissionFromTheMembershipOfThatTenant()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("bob@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");
        var globex = await database.AddTenantAsync("Globex Oy");

        await database.AddMembershipAsync(user, acme, Permissions.Patch<Invoice>());
        await database.AddMembershipAsync(user, globex, Permissions.Insert<Invoice>());

        var checker = CreateChecker(database);

        Assert.True(await checker.HasPermissionAsync(Principal(user.Id), acme.Id, Permissions.Patch<Invoice>()));
        Assert.False(await checker.HasPermissionAsync(Principal(user.Id), acme.Id, Permissions.Insert<Invoice>()));
        Assert.True(await checker.HasPermissionAsync(Principal(user.Id), globex.Id, "Invoice:Insert"));
    }

    [Fact]
    public async Task DeniesAUserWithoutAMembership()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("bob@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");

        var checker = CreateChecker(database);

        Assert.False(await checker.HasPermissionAsync(Principal(user.Id), acme.Id, Permissions.Patch<Invoice>()));
    }

    [Fact]
    public async Task DeniesAPrincipalWithoutAUserId()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var acme = await database.AddTenantAsync("Acme Oy");

        var checker = CreateChecker(database);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([], authenticationType: "test"));

        Assert.False(await checker.HasPermissionAsync(anonymous, acme.Id, Permissions.Patch<Invoice>()));
    }

    [Fact]
    public async Task AcceptsARawGuidTenantId()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("bob@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");

        await database.AddMembershipAsync(user, acme, Permissions.Patch<Invoice>());

        var checker = CreateChecker(database);

        Assert.True(await checker.HasPermissionAsync(Principal(user.Id), acme.Id.Value, Permissions.Patch<Invoice>()));
    }

    private static ClaimsPrincipal Principal(Guid userId) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            authenticationType: "test"));

    private static MembershipTenantPermissionChecker CreateChecker(UserTestDatabase database) =>
        new(new TenantPermissionService<TestUserDbContext>(database.Context));

    private sealed record Invoice;
}
