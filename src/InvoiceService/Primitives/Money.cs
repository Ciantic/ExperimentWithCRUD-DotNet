using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Common.TypeScript;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InvoiceService.Primitives;

/// <summary>
/// Monetary amount with two decimals. Maps to <c>numeric(14,2)</c>.
/// </summary>
[JsonConverter(typeof(MoneyJsonConverter))]
public readonly record struct Money(decimal Amount) : ITypeScriptType
{
    public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
    {
        Name = nameof(Money),
        TypeScriptType = """string & Brand<"Money">""",
        ZodSchema = """z.string().regex(/^-?\d+(?:\.\d{1,2})?$/).brand<"Money">()""",
        Description = "Monetary amount with up to two decimal places.",
        UsesBrand = true,
    };
    public static Money Zero => new(0m);

    public static Money From(decimal amount) =>
        new(decimal.Round(amount, 2, MidpointRounding.AwayFromZero));

    public static Money operator +(Money left, Money right) => From(left.Amount + right.Amount);

    public static Money operator -(Money left, Money right) => From(left.Amount - right.Amount);

    public override string ToString() => Amount.ToString("0.00", CultureInfo.InvariantCulture);
}

public sealed class MoneyJsonConverter : JsonConverter<Money>
{
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return Money.From(amount);
        }

        throw new JsonException("Money must be a decimal string.");
    }

    public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

internal sealed class MoneyConverter : ValueConverter<Money, decimal>
{
    public MoneyConverter() : base(value => value.Amount, value => new Money(value))
    {
    }
}
