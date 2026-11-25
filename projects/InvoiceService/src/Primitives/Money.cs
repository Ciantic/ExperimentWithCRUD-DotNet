using System.Globalization;

namespace InvoiceService.Primitives;

/// <summary>
/// Monetary amount with two decimals. Maps to <c>numeric(14,2)</c>.
/// </summary>
public readonly record struct Money(decimal Amount)
{
    public static Money Zero => new(0m);

    public static Money From(decimal amount) =>
        new(decimal.Round(amount, 2, MidpointRounding.AwayFromZero));

    public static Money operator +(Money left, Money right) => From(left.Amount + right.Amount);

    public static Money operator -(Money left, Money right) => From(left.Amount - right.Amount);

    public override string ToString() => Amount.ToString("0.00", CultureInfo.InvariantCulture);
}
