using InvoiceService.Primitives;
using UserService.Models;

namespace InvoiceService.Models;

/// <summary>Customer master data. Maps to the <c>customer</c> table.</summary>
public sealed record Customer
{
    public required CustomerId Id { get; init; }

    public required TenantId TenantId { get; init; }

    public required string Name { get; init; }

    public required string Email { get; init; }

    public required string Address { get; init; }

    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed customer identifier.</summary>
public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
