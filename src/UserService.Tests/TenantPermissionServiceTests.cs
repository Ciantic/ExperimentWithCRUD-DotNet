using Common.Authorization;
using Microsoft.EntityFrameworkCore;
using UserService.Authorization;
using UserService.Models;

namespace UserService.Tests;

public sealed class TenantPermissionServiceTests
{
    [Fact]
    public async Task PermissionsRoundTripPerMembership()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("alice@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");
        var globex = await database.AddTenantAsync("Globex Oy");

        await database.AddMembershipAsync(user, acme, "invoice:patch", "invoice:insert");
        await database.AddMembershipAsync(user, globex, "invoice:patch");

        database.Context.ChangeTracker.Clear();

        var memberships = await database.Context.Memberships
            .AsNoTracking()
            .ToListAsync();

        Assert.Equal(2, memberships.Count);
        Assert.Equal(
            ["invoice:insert", "invoice:patch"],
            memberships.Single(m => m.TenantId == acme.Id).Permissions.Order());
        Assert.Equal(
            ["invoice:patch"],
            memberships.Single(m => m.TenantId == globex.Id).Permissions.Order());
    }

    [Fact]
    public async Task GetPermissionsAsyncReturnsOnlyTheRequestedTenant()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("alice@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");
        var globex = await database.AddTenantAsync("Globex Oy");

        await database.AddMembershipAsync(user, acme, "invoice:patch", "invoice:insert");
        await database.AddMembershipAsync(user, globex, "customer:patch");

        var service = new TenantPermissionService<TestUserDbContext>(database.Context);

        Assert.Equal(
            ["invoice:insert", "invoice:patch"],
            (await service.GetPermissionsAsync(user.Id, acme.Id)).Order());
        Assert.Equal(
            ["customer:patch"],
            (await service.GetPermissionsAsync(user.Id, globex.Id)).Order());
    }

    [Fact]
    public async Task GetPermissionsAsyncReturnsEmptyForAMissingMembership()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("alice@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");

        var service = new TenantPermissionService<TestUserDbContext>(database.Context);

        Assert.Empty(await service.GetPermissionsAsync(user.Id, acme.Id));
        Assert.Empty(await service.GetPermissionsAsync(Guid.NewGuid(), acme.Id));
    }

    [Fact]
    public async Task HasPermissionAsyncChecksTheMembershipAndNormalizesTheName()
    {
        await using var database = await UserTestDatabase.CreateAsync();
        var user = await database.AddUserAsync("bob@acme.test");
        var acme = await database.AddTenantAsync("Acme Oy");
        var globex = await database.AddTenantAsync("Globex Oy");

        await database.AddMembershipAsync(user, acme, Permissions.Patch<Invoice>());

        var service = new TenantPermissionService<TestUserDbContext>(database.Context);

        Assert.True(await service.HasPermissionAsync(user.Id, acme.Id, Permissions.Patch<Invoice>()));
        Assert.True(await service.HasPermissionAsync(user.Id, acme.Id, "Invoice:Patch"));
        Assert.False(await service.HasPermissionAsync(user.Id, acme.Id, Permissions.Insert<Invoice>()));
        Assert.False(await service.HasPermissionAsync(user.Id, globex.Id, Permissions.Patch<Invoice>()));
    }

    [Fact]
    public async Task MembershipHasPermissionUsesTheConvention()
    {
        var membership = new Membership
        {
            UserId = Guid.NewGuid(),
            TenantId = TenantId.New(),
            Permissions = [Permissions.Patch<Invoice>()],
        };

        Assert.True(membership.HasPermission("Invoice:Patch"));
        Assert.False(membership.HasPermission(Permissions.Insert<Invoice>()));
    }

    private sealed record Invoice;
}
