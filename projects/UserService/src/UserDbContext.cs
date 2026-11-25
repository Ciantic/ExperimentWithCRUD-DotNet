using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using UserService.Persistence;

namespace UserService;

/// <summary>ASP.NET Core Identity context for tenants, users and roles.</summary>
public sealed class UserDbContext(DbContextOptions<UserDbContext> options)
    : IdentityDbContext<User, Role, Guid>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // UserService owns the tenant table; other contexts apply the same mapping.
        builder.ApplyConfiguration(new TenantConfiguration());

        builder.Entity<User>(user =>
        {
            // A user belongs to exactly one tenant.
            user.HasOne(u => u.Tenant)
                .WithMany()
                .HasForeignKey(u => u.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            user.HasIndex(u => u.TenantId);
        });
    }
}
