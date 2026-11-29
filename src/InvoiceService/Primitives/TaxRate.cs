using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Common.TypeScript;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InvoiceService.Primitives;

/// <summary>
/// A tax rate stored as a fraction (0.2550 == 25.50 %). Maps to <c>numeric(5,4)</c>.
/// </summary>
[JsonConverter(typeof(TaxRateJsonConverter))]
public readonly record struct TaxRate(decimal Value) : ITypeScriptType
{
    public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
    {
        Name = nameof(TaxRate),
        TypeScriptType = """string & Brand<"TaxRate">""",
        ZodSchema = """z.string().regex(/^-?\d+(?:\.\d+)?(?:\s*%)?$/).brand<"TaxRate">()""",
        Description = "Tax rate formatted as a percentage string (e.g. '25.5 %') or decimal fraction.",
        UsesBrand = true,
    };
    public decimal Percent => Value * 100m;

    public static TaxRate FromPercent(decimal percent) => new(percent / 100m);

    public override string ToString() => $"{Percent:0.##} %";
}

public sealed class TaxRateJsonConverter : JsonConverter<TaxRate>
{
    public override TaxRate Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString()?.Trim();
        if (text is null)
        {
            throw new JsonException("TaxRate must be a percentage string.");
        }

        var isPercentage = text.EndsWith('%');
        var number = isPercentage ? text[..^1].TrimEnd() : text;
        if (decimal.TryParse(number, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
        {
            return isPercentage ? TaxRate.FromPercent(value) : new TaxRate(value);
        }

        throw new JsonException("TaxRate must be a percentage string.");
    }

    public override void Write(Utf8JsonWriter writer, TaxRate value, JsonSerializerOptions options) =>
        writer.WriteStringValue($"{value.Percent.ToString("0.##", CultureInfo.InvariantCulture)} %");
}

internal sealed class TaxRateConverter : ValueConverter<TaxRate, decimal>
{
    public TaxRateConverter() : base(value => value.Value, value => new TaxRate(value))
    {
    }
}
