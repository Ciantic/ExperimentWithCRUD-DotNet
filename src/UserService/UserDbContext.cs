using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using UserService.Persistence;

namespace UserService;

/// <summary>ASP.NET Core Identity context for tenants, users and roles.</summary>
/// <remarks>
/// Not sealed: hosts can derive a context that composes this model with the
/// models of other services. Deriving contexts pass their own
/// <see cref="DbContextOptions"/> through the protected constructor.
/// </remarks>
public class UserDbContext : IdentityDbContext<User, Role, Guid>
{
    public UserDbContext(DbContextOptions<UserDbContext> options)
        : base(options)
    {
    }

    /// <summary>Constructor for derived contexts, whose options have a different context type.</summary>
    protected UserDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Membership> Memberships => Set<Membership>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // UserService owns the tenant table; other contexts apply the same mapping.
        builder.ApplyConfiguration(new TenantConfiguration());

        builder.Entity<Membership>(membership =>
        {
            membership.HasOne(m => m.User)
                .WithMany(u => u.Memberships)
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            membership.HasOne(m => m.Tenant)
                .WithMany()
                .HasForeignKey(m => m.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
