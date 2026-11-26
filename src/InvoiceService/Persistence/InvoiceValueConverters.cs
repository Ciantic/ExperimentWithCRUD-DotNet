using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InvoiceService;

internal sealed class CustomerIdConverter : ValueConverter<CustomerId, Guid>
{
    public CustomerIdConverter() : base(value => value.Value, value => new CustomerId(value))
    {
    }
}

internal sealed class SellerIdConverter : ValueConverter<SellerId, Guid>
{
    public SellerIdConverter() : base(value => value.Value, value => new SellerId(value))
    {
    }
}

internal sealed class InvoiceIdConverter : ValueConverter<InvoiceId, Guid>
{
    public InvoiceIdConverter() : base(value => value.Value, value => new InvoiceId(value))
    {
    }
}

internal sealed class InvoiceRowIdConverter : ValueConverter<InvoiceRowId, Guid>
{
    public InvoiceRowIdConverter() : base(value => value.Value, value => new InvoiceRowId(value))
    {
    }
}

internal sealed class MoneyConverter : ValueConverter<Money, decimal>
{
    public MoneyConverter() : base(value => value.Amount, value => new Money(value))
    {
    }
}

internal sealed class TaxRateConverter : ValueConverter<TaxRate, decimal>
{
    public TaxRateConverter() : base(value => value.Value, value => new TaxRate(value))
    {
    }
}

internal sealed class LanguageCodeConverter : ValueConverter<LanguageCode, string>
{
    public LanguageCodeConverter() : base(value => value.Value, value => new LanguageCode(value))
    {
    }
}

internal sealed class EmailAddressConverter : ValueConverter<EmailAddress, string>
{
    public EmailAddressConverter() : base(value => value.Value, value => new EmailAddress(value))
    {
    }
}
