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

/// <summary>Invoice line. Maps to the <c>invoice_row</c> table.</summary>
[Index(nameof(InvoiceId))]
[DbPatchable]
[DbInsertable]
[DbQueryable]
[InsertableEndpoint(typeof(IInvoiceDbContext), "api/invoice-rows")]
public sealed record InvoiceRow
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceRowId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceId InvoiceId { get; init; }

    public string? Description { get; init; }

    [Precision(12, 3)]
    public decimal? Quantity { get; init; }

    public string? Unit { get; init; }

    public Money? UnitPrice { get; init; }

    public TaxRate? TaxRate { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TaxAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TotalAmount { get; init; }

    [DbCreatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    [DbVersion]
    public long Version { get; init; }
}

/// <summary>Strongly typed invoice row identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<InvoiceRowId>))]
public readonly record struct InvoiceRowId(Guid Value) : IGuidId<InvoiceRowId>
{
    public static InvoiceRowId New() => new(Guid.CreateVersion7());

    public static InvoiceRowId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class InvoiceRowIdConverter : ValueConverter<InvoiceRowId, Guid>
{
    public InvoiceRowIdConverter() : base(value => value.Value, value => new InvoiceRowId(value))
    {
    }
}

internal sealed class InvoiceRowConfiguration : IEntityTypeConfiguration<InvoiceRow>
{
    public void Configure(EntityTypeBuilder<InvoiceRow> builder)
    {
        builder.ToTable("InvoiceRows");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");

        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasDefaultValue(0L);
    }
}
