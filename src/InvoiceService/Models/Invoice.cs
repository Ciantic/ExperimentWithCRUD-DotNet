using Common.Attributes;
using Common.Serialization;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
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
[PatchableEndpoint(typeof(IInvoiceDbContext), "api/invoices")]
[InsertableEndpoint(typeof(IInvoiceDbContext), "api/invoices")]
public sealed record Invoice
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required InvoiceId Id { get; init; }

    [DbTenant]
    public required TenantId TenantId { get; init; }

    [RegularExpression(
        @"^[A-Za-z0-9]+$",
        ErrorMessage = "Invoice number must be alphanumeric without spaces.")]
    public string? Number { get; init; }

    public CustomerId? CustomerId { get; init; }

    public SellerId? SellerId { get; init; }

    public LanguageCode? Language { get; init; }

    public DateOnly? IssueDate { get; init; }

    public DateOnly? DueDate { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TaxAmount { get; init; }

    /// <summary>Generated column: <c>net_amount + tax_amount</c>.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public Money TotalAmount { get; init; }

    public string? Notes { get; init; }

    [DbCreatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DbUpdatedAt]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    [DbDeletedAt]
    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>Optimistic concurrency token, bumped by database triggers.</summary>
    [DbVersion]
    [ConcurrencyCheck]
    public long Version { get; init; }

    public Tenant? Tenant { get; init; }

    public Customer? Customer { get; init; }

    public Seller? Seller { get; init; }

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
