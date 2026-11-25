using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvoiceService.Models;

/// <summary>Invoice header. Maps to the <c>invoice</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
[Index(nameof(Number), IsUnique = true)]
[Index(nameof(CustomerId))]
public sealed record Invoice
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required InvoiceId Id { get; init; }

    public required TenantId TenantId { get; init; }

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

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>Optimistic concurrency token, bumped by database triggers.</summary>
    [ConcurrencyCheck]
    public long Version { get; init; }

    public Tenant? Tenant { get; init; }

    public Customer? Customer { get; init; }

    public Seller? Seller { get; init; }

    public List<InvoiceRow> Rows { get; init; } = [];
}

/// <summary>Strongly typed invoice identifier.</summary>
[JsonConverter(typeof(InvoiceIdJsonConverter))]
public readonly record struct InvoiceId(Guid Value)
{
    public static InvoiceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public sealed class InvoiceIdJsonConverter : JsonConverter<InvoiceId>
{
    public override InvoiceId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (Guid.TryParse(reader.GetString(), out var value))
        {
            return new InvoiceId(value);
        }

        throw new JsonException("InvoiceId must be a valid GUID string.");
    }

    public override void Write(Utf8JsonWriter writer, InvoiceId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
