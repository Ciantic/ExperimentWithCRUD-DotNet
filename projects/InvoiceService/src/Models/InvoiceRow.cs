using InvoiceService.Primitives;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Invoice line. Maps to the <c>invoice_row</c> table.</summary>
public sealed record InvoiceRow
{
    public required InvoiceRowId Id { get; init; }

    public required TenantId TenantId { get; init; }

    public required InvoiceId InvoiceId { get; init; }

    public string? Description { get; init; }

    public decimal? Quantity { get; init; }

    public string? Unit { get; init; }

    public Money? UnitPrice { get; init; }

    public TaxRate? TaxRate { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    public Money NetAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    public Money TaxAmount { get; init; }

    /// <summary>Maintained by the <c>invoice_row_amounts</c> trigger.</summary>
    public Money TotalAmount { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed invoice row identifier.</summary>
public readonly record struct InvoiceRowId(Guid Value)
{
    public static InvoiceRowId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
