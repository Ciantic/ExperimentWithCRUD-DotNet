namespace InvoiceService.Primitives;

/// <summary>
/// A tax rate stored as a fraction (0.2550 == 25.50 %). Maps to <c>numeric(5,4)</c>.
/// </summary>
public readonly record struct TaxRate(decimal Value)
{
    public decimal Percent => Value * 100m;

    public static TaxRate FromPercent(decimal percent) => new(percent / 100m);

    public override string ToString() => $"{Percent:0.##} %";
}
