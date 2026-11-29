using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Common.TypeScript;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InvoiceService.Primitives;

/// <summary>E-mail address value object. Validity is checked at validation boundaries.</summary>
[JsonConverter(typeof(EmailAddressJsonConverter))]
public readonly record struct EmailAddress(string Value) : IValidatableObject, ITypeScriptType
{
    public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
    {
        Name = nameof(EmailAddress),
        TypeScriptType = """string & Brand<"EmailAddress">""",
        ZodSchema = """z.email().brand<"EmailAddress">()""",
        Description = "E-mail address value object.",
        UsesBrand = true,
    };
    private static readonly EmailAddressAttribute Validator = new();

    public static EmailAddress From(string value) => new(value.Trim());

    public static bool IsValid(string? value) => value is not null && Validator.IsValid(value);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!IsValid(Value))
        {
            yield return new ValidationResult(
                "The email address is not valid.",
                [nameof(Value)]);
        }
    }

    public override string ToString() => Value;
}

public sealed class EmailAddressJsonConverter : JsonConverter<EmailAddress>
{
    public override EmailAddress Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) =>
        EmailAddress.From(reader.GetString()
            ?? throw new JsonException("EmailAddress must be a string."));

    public override void Write(
        Utf8JsonWriter writer,
        EmailAddress value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}

internal sealed class EmailAddressConverter : ValueConverter<EmailAddress, string>
{
    public EmailAddressConverter() : base(value => value.Value, value => new EmailAddress(value))
    {
    }
}
