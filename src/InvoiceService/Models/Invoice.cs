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

/// <summary>Invoice header. Maps to the <c>invoice</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[Index(nameof(Number), IsUnique = true)]
[Index(nameof(CustomerId))]
[DbPatchable]
[DbInsertable]
[DbQueryable]
[PatchableEndpoint(typeof(IInvoiceDbContext), "api/invoices")]
[InsertableEndpoint(typeof(IInvoiceDbContext), "api/invoices")]
[QueryableEndpoint(typeof(IInvoiceDbContext), "api/invoices")]
public sealed record Invoice
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Eq, Op.Any)]
    public required InvoiceId Id { get; init; }

    [DbTenant]
    [DbQueryOps(Op.Eq)]
    public required TenantId TenantId { get; init; }

    [RegularExpression(
        @"^[A-Za-z0-9]+$",
        ErrorMessage = "Invoice number must be alphanumeric without spaces.")]
    [DbQueryOps(Op.Eq, Op.Any, Op.StartsWith, Op.ILike, Op.IsNull)]
    public string? Number { get; init; }

    [DbQueryOps(Op.Eq, Op.Neq, Op.Any, Op.IsNull)]
    public CustomerId? CustomerId { get; init; }

    [DbQueryOps(Op.Eq, Op.Any)]
    public SellerId? SellerId { get; init; }

    public LanguageCode? Language { get; init; }

    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte, Op.IsNull)]
    public DateOnly? IssueDate { get; init; }

    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte, Op.IsNull)]
    public DateOnly? DueDate { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TaxAmount { get; init; }

    /// <summary>Generated column: <c>net_amount + tax_amount</c>.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    [DbQueryOps(Op.Eq, Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public Money TotalAmount { get; init; }

    public string? Notes { get; init; }

    [DbCreatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [DbQueryOps(Op.Gt, Op.Gte, Op.Lt, Op.Lte)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    [DbDeletedAt]
    [DbQueryOps(Op.IsNull)]
    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>Optimistic concurrency token, bumped by database triggers.</summary>
    [DbVersion]
    [ConcurrencyCheck]
    public long Version { get; init; }

    public Tenant? Tenant { get; init; }

    [DbInclude]
    public Customer? Customer { get; init; }

    public Seller? Seller { get; init; }

    [DbInclude]
    public List<InvoiceRow> Rows { get; init; } = [];
}

/// <summary>Strongly typed invoice identifier.</summary>
[JsonConverter(typeof(GuidIdJsonConverter<InvoiceId>))]
public readonly record struct InvoiceId(Guid Value) : IGuidId<InvoiceId>
{
    public static InvoiceId New() => new(Guid.CreateVersion7());

    public static InvoiceId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

internal sealed class InvoiceIdConverter : ValueConverter<InvoiceId, Guid>
{
    public InvoiceIdConverter() : base(value => value.Value, value => new InvoiceId(value))
    {
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");

        builder.Property(x => x.Id).HasDefaultValueSql("uuidv7()");
        builder.Property(x => x.NetAmount).HasDefaultValue(Money.Zero);
        builder.Property(x => x.TaxAmount).HasDefaultValue(Money.Zero);
        builder.Property(x => x.TotalAmount)
            .HasComputedColumnSql("\"NetAmount\" + \"TaxAmount\"", stored: false);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasDefaultValue(0L);

        // invoice_tenant_id_fkey
        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_tenant_id_customer_id_fkey -> customer (tenant_id, id)
        builder.HasOne(x => x.Customer)
            .WithMany(x => x.Invoices)
            .HasForeignKey(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_tenant_id_seller_id_fkey -> seller (tenant_id, id)
        builder.HasOne(x => x.Seller)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.SellerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.NoAction);

        // invoice_row_tenant_id_invoice_id_fkey, ON DELETE CASCADE
        builder.HasMany(x => x.Rows)
            .WithOne()
            .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
