using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UserService.Models;

/// <summary>Tenant that owns users and, in turn, invoicing data.</summary>
public sealed record Tenant
{
    [Key]
    public required TenantId Id { get; init; }

    [Required]
    public required string Name { get; init; }
}

/// <summary>Strongly typed tenant identifier. Every aggregate is scoped by a tenant.</summary>
[JsonConverter(typeof(TenantIdJsonConverter))]
public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public sealed class TenantIdJsonConverter : JsonConverter<TenantId>
{
    public override TenantId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (Guid.TryParse(reader.GetString(), out var value))
        {
            return new TenantId(value);
        }

        throw new JsonException("TenantId must be a valid GUID string.");
    }

    public override void Write(Utf8JsonWriter writer, TenantId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
