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

/// <summary>Customer master data. Maps to the <c>customer</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[DbPatchable]
[DbInsertable]
[DbQueryable]
public sealed record Customer
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required CustomerId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    public required string Name { get; init; }

    public required EmailAddress Email { get; init; }

    public required string Address { get; init; }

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

    [DbInclude]
    public List<Invoice> Invoices { get; init; } = [];
}

/// <summary>Strongly typed customer identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<CustomerId>))]
public readonly record struct CustomerId(Guid Value) : IGuidId<CustomerId>
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public static CustomerId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class CustomerIdConverter : ValueConverter<CustomerId, Guid>
{
    public CustomerIdConverter() : base(value => value.Value, value => new CustomerId(value))
    {
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasDefaultValue(0L);

        // customer_tenant_id_fkey
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
