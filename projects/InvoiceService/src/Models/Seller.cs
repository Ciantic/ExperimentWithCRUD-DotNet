using InvoiceService.Primitives;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Seller (issuer) master data. Maps to the <c>seller</c> table.</summary>
public sealed record Seller
{
    public required SellerId Id { get; init; }

    public required TenantId TenantId { get; init; }

    public required string Name { get; init; }

    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed seller identifier.</summary>
public readonly record struct SellerId(Guid Value)
{
    public static SellerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
