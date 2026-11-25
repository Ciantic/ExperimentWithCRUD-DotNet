using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvoiceService.Models;

/// <summary>Invoice line. Maps to the <c>invoice_row</c> table.</summary>
[Index(nameof(InvoiceId))]
public sealed record InvoiceRow
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required InvoiceRowId Id { get; init; }

    public required TenantId TenantId { get; init; }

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

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed invoice row identifier.</summary>
[JsonConverter(typeof(InvoiceRowIdJsonConverter))]
public readonly record struct InvoiceRowId(Guid Value)
{
    public static InvoiceRowId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public sealed class InvoiceRowIdJsonConverter : JsonConverter<InvoiceRowId>
{
    public override InvoiceRowId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (Guid.TryParse(reader.GetString(), out var value))
        {
            return new InvoiceRowId(value);
        }

        throw new JsonException("InvoiceRowId must be a valid GUID string.");
    }

    public override void Write(Utf8JsonWriter writer, InvoiceRowId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
