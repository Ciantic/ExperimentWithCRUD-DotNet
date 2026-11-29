using System.Text.Json;
using System.Text.Json.Serialization;
using Common.TypeScript;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InvoiceService.Primitives;

/// <summary>
/// ISO 639-1 language code (e.g. <c>fi</c>, <c>en</c>).
/// </summary>
[JsonConverter(typeof(LanguageCodeJsonConverter))]
public readonly record struct LanguageCode(string Value) : ITypeScriptType
{
    public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
    {
        Name = nameof(LanguageCode),
        TypeScriptType = """string & Brand<"LanguageCode">""",
        ZodSchema = """z.string().regex(/^[a-zA-Z]{2}$/).brand<"LanguageCode">()""",
        Description = "ISO 639-1 language code (e.g. 'fi', 'en').",
        UsesBrand = true,
    };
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

internal sealed class LanguageCodeConverter : ValueConverter<LanguageCode, string>
{
    public LanguageCodeConverter() : base(value => value.Value, value => new LanguageCode(value))
    {
    }
}
