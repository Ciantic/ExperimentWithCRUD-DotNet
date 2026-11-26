using System.Text.Json;
using System.Text.Json.Serialization;

namespace InvoiceService.Primitives;

/// <summary>
/// ISO 639-1 language code (e.g. <c>fi</c>, <c>en</c>).
/// </summary>
[JsonConverter(typeof(LanguageCodeJsonConverter))]
public readonly record struct LanguageCode(string Value)
{
    public static LanguageCode From(string value) => new(value.Trim().ToLowerInvariant());

    public override string ToString() => Value;
}

public sealed class LanguageCodeJsonConverter : JsonConverter<LanguageCode>
{
    public override LanguageCode Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) =>
        LanguageCode.From(reader.GetString()
            ?? throw new JsonException("LanguageCode must be a string."));

    public override void Write(
        Utf8JsonWriter writer,
        LanguageCode value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
