using Common.Attributes;
using Common.Serialization;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace InvoiceService.Models;

/// <summary>Seller (issuer) master data. Maps to the <c>seller</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[DbPatchable]
[DbInsertable]
public sealed record Seller
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required SellerId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    public required string Name { get; init; }

    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    [DbCreatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    [DbVersion]
    public long Version { get; init; }
}

/// <summary>Strongly typed seller identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<SellerId>))]
public readonly record struct SellerId(Guid Value) : IGuidId<SellerId>
{
    public static SellerId New() => new(Guid.CreateVersion7());

    public static SellerId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class SellerIdConverter : ValueConverter<SellerId, Guid>
{
    public SellerIdConverter() : base(value => value.Value, value => new SellerId(value))
    {
    }
}

internal sealed class SellerConfiguration : IEntityTypeConfiguration<Seller>
{
    public void Configure(EntityTypeBuilder<Seller> builder)
    {
        builder.ToTable("Sellers");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasDefaultValue(0L);

        // seller_tenant_id_fkey
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
