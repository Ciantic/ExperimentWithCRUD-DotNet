using InvoiceService.Primitives;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Invoice header. Maps to the <c>invoice</c> table.</summary>
public sealed record Invoice
{
    public required InvoiceId Id { get; init; }

    public required TenantId TenantId { get; init; }

    public string? Number { get; init; }

    public CustomerId? CustomerId { get; init; }

    public SellerId? SellerId { get; init; }

    public LanguageCode? Language { get; init; }

    public DateOnly? IssueDate { get; init; }

    public DateOnly? DueDate { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_totals</c> trigger.</summary>
    public Money TaxAmount { get; init; }

    /// <summary>Generated column: <c>net_amount + tax_amount</c>.</summary>
    public Money TotalAmount { get; init; }

    public string? Notes { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>Optimistic concurrency token, bumped by database triggers.</summary>
    public long Version { get; init; }

    public Tenant? Tenant { get; init; }

    public Customer? Customer { get; init; }

    public Seller? Seller { get; init; }

    public List<InvoiceRow> Rows { get; init; } = [];
}

/// <summary>Strongly typed invoice identifier.</summary>
public readonly record struct InvoiceId(Guid Value)
{
    public static InvoiceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
