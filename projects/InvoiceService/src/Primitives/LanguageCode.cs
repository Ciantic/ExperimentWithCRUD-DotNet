namespace InvoiceService.Primitives;

/// <summary>
/// ISO 639-1 language code (e.g. <c>fi</c>, <c>en</c>).
/// </summary>
public readonly record struct LanguageCode(string Value)
{
    public static LanguageCode From(string value) => new(value.Trim().ToLowerInvariant());

    public override string ToString() => Value;
}
