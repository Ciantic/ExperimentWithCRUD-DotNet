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
            membership.ToTable("membership");

            // A user joins a tenant at most once.
            membership.HasKey(m => new { m.UserId, m.TenantId });
            membership.Property(m => m.UserId).HasColumnName("user_id");
            membership.Property(m => m.TenantId).HasColumnName("tenant_id");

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
