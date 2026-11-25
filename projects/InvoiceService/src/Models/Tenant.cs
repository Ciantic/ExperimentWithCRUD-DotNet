namespace InvoiceService.Models;

/// <summary>
/// Tenant that owns all invoicing data. The <c>tenant</c> table was not part of
/// the schema dump, so only the referenced key is modelled here.
/// </summary>
public sealed record Tenant
{
    public required TenantId Id { get; init; }
}

/// <summary>Strongly typed tenant identifier. Every aggregate is scoped by a tenant.</summary>
public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
