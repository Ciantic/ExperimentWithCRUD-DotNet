using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvoiceService.Models;

/// <summary>Customer master data. Maps to the <c>customer</c> table.</summary>
[Index(nameof(TenantId), nameof(Id), IsUnique = true)]
public sealed record Customer
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required CustomerId Id { get; init; }

    public required TenantId TenantId { get; init; }

    [Required]
    public required string Name { get; init; }

    [Required]
    public required string Email { get; init; }

    [Required]
    public required string Address { get; init; }

    [Required]
    public required string BusinessId { get; init; }

    public string? EInvoiceAddress { get; init; }

    public string? EInvoiceOperator { get; init; }

    public LanguageCode? Language { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset CreatedAt { get; init; }

    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public required DateTimeOffset UpdatedAt { get; init; }

    public long Version { get; init; }
}

/// <summary>Strongly typed customer identifier.</summary>
[JsonConverter(typeof(CustomerIdJsonConverter))]
public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public sealed class CustomerIdJsonConverter : JsonConverter<CustomerId>
{
    public override CustomerId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (Guid.TryParse(reader.GetString(), out var value))
        {
            return new CustomerId(value);
        }

        throw new JsonException("CustomerId must be a valid GUID string.");
    }

    public override void Write(Utf8JsonWriter writer, CustomerId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
