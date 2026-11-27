using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;
using UserService;
using UserService.Models;

namespace UserService.Tests;

/// <summary>Creates a disposable database with the user model and seeds tenants, users and memberships.</summary>
internal sealed class UserTestDatabase : IAsyncDisposable
{
    private UserTestDatabase(NpgsqlDataSource dataSource, TestUserDbContext context)
    {
        DataSource = dataSource;
        Context = context;
    }

    public NpgsqlDataSource DataSource { get; }

    public TestUserDbContext Context { get; }

    public static async Task<UserTestDatabase> CreateAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();

        var options = new DbContextOptionsBuilder<TestUserDbContext>()
            .UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0))
            .Options;

        var context = new TestUserDbContext(options);
        await context.Database.EnsureCreatedAsync();

        return new UserTestDatabase(dataSource, context);
    }

    public async Task<Tenant> AddTenantAsync(string name)
    {
        var tenant = new Tenant { Id = TenantId.New(), Name = name };
        Context.Tenants.Add(tenant);
        await Context.SaveChangesAsync();
        return tenant;
    }

    public async Task<User> AddUserAsync(string userName)
    {
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            SecurityStamp = Guid.CreateVersion7().ToString(),
            ConcurrencyStamp = Guid.CreateVersion7().ToString(),
        };

        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        return user;
    }

    public async Task<Membership> AddMembershipAsync(User user, Tenant tenant, params string[] permissions)
    {
        var membership = new Membership
        {
            UserId = user.Id,
            TenantId = tenant.Id,
            Permissions = [.. permissions],
        };

        Context.Memberships.Add(membership);
        await Context.SaveChangesAsync();
        return membership;
    }

    public async ValueTask DisposeAsync()
    {
        await Context.DisposeAsync();
        await DataSource.DisposeAsync();
    }
}
