using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UserService.Models;

namespace UserService.Persistence;

/// <summary>
/// Mapping for the shared <c>tenant</c> table. Every DbContext that maps
/// <see cref="Tenant"/> applies this configuration, so the table definition
/// lives in one place.
/// </summary>
public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenant");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.Name).HasColumnName("name").IsRequired();
    }
}

/// <summary>Stores <see cref="TenantId"/> as a PostgreSQL <c>uuid</c>.</summary>
public sealed class TenantIdConverter : ValueConverter<TenantId, Guid>
{
    public TenantIdConverter() : base(value => value.Value, value => new TenantId(value))
    {
    }
}
