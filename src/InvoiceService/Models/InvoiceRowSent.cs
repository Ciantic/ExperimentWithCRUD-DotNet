using Common.Attributes;
using Common.Serialization;
using InvoiceService.Errors;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Immutable snapshot of a sent invoice line. Maps to the <c>InvoiceRowSents</c> table.</summary>
[Index(nameof(InvoiceSentId))]
[DbQueryable]
[QueryableEndpoint(typeof(IInvoiceDbContext), "api/invoice-rows-sent")]
public sealed record InvoiceRowSent
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceRowSentId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceSentId InvoiceSentId { get; init; }

    [Required(ErrorMessage = "Row description is required.")]
    public required string Description { get; init; }

    [Precision(12, 3)]
    public required decimal Quantity { get; init; }

    [Required(ErrorMessage = "Row unit is required.")]
    public required string Unit { get; init; }

    public required Money UnitPrice { get; init; }

    public required TaxRate TaxRate { get; init; }

    /// <summary>Maintained by the <c>invoice_sent_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_sent_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TaxAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_sent_row_amounts</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TotalAmount { get; init; }

    /// <summary>Creates a sent row snapshot from a draft <see cref="InvoiceRow"/>.</summary>
    public static InvoiceRowSent From(InvoiceRow row, InvoiceSentId invoiceSentId)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new InvoiceRowSent
        {
            Id = InvoiceRowSentId.New(),
            TenantId = row.TenantId,
            InvoiceSentId = invoiceSentId,
            Description = row.Description ?? throw new InvoiceIncompleteException("Row description is required."),
            Quantity = row.Quantity ?? throw new InvoiceIncompleteException("Row quantity is required."),
            Unit = row.Unit ?? throw new InvoiceIncompleteException("Row unit is required."),
            UnitPrice = row.UnitPrice ?? throw new InvoiceIncompleteException("Row unit price is required."),
            TaxRate = row.TaxRate ?? throw new InvoiceIncompleteException("Row tax rate is required."),
        };
    }
}

/// <summary>Strongly typed sent invoice row identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<InvoiceRowSentId>))]
public readonly record struct InvoiceRowSentId(Guid Value) : IGuidId<InvoiceRowSentId>
{
    public static InvoiceRowSentId New() => new(Guid.CreateVersion7());

    public static InvoiceRowSentId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class InvoiceRowSentIdConverter : ValueConverter<InvoiceRowSentId, Guid>
{
    public InvoiceRowSentIdConverter() : base(value => value.Value, value => new InvoiceRowSentId(value))
    {
    }
}

internal sealed class InvoiceRowSentConfiguration : IEntityTypeConfiguration<InvoiceRowSent>
{
    public void Configure(EntityTypeBuilder<InvoiceRowSent> builder)
    {
        builder.ToTable("InvoiceRowSents");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
