using System.Text.Json;
using InvoiceService.Models;
using InvoiceService.Primitives;
using UserService.Models;

namespace InvoiceService.Tests;

public sealed class JsonValueObjectTests
{
    [Fact]
    public void StronglyTypedIdentifiersSerializeAsStrings()
    {
        var value = Guid.Parse("019ab7b0-11e0-7e9e-87a4-f8f4c4d3f1a2");

        Assert.Equal($"\"{value}\"", JsonSerializer.Serialize(new TenantId(value)));
        Assert.Equal($"\"{value}\"", JsonSerializer.Serialize(new CustomerId(value)));
        Assert.Equal($"\"{value}\"", JsonSerializer.Serialize(new SellerId(value)));
        Assert.Equal($"\"{value}\"", JsonSerializer.Serialize(new InvoiceId(value)));
        Assert.Equal($"\"{value}\"", JsonSerializer.Serialize(new InvoiceRowId(value)));
    }

    [Fact]
    public void ValueObjectsUseCompactStringRepresentationsAndRoundTrip()
    {
        var money = Money.From(125.505m);
        var taxRate = TaxRate.FromPercent(25.5m);
        var languageCode = LanguageCode.From(" FI ");

        var moneyJson = JsonSerializer.Serialize(money);
        var taxRateJson = JsonSerializer.Serialize(taxRate);
        var languageCodeJson = JsonSerializer.Serialize(languageCode);

        Assert.Equal("\"125.51\"", moneyJson);
        Assert.Equal("\"25.5 %\"", taxRateJson);
        Assert.Equal("\"fi\"", languageCodeJson);
        Assert.Equal(money, JsonSerializer.Deserialize<Money>(moneyJson));
        Assert.Equal(taxRate, JsonSerializer.Deserialize<TaxRate>(taxRateJson));
        Assert.Equal(languageCode, JsonSerializer.Deserialize<LanguageCode>(languageCodeJson));
    }

    [Fact]
    public void EmailAddressUsesCompactStringRepresentationAndRoundTrips()
    {
        var email = EmailAddress.From("  billing@customer.test  ");

        var json = JsonSerializer.Serialize(email);

        Assert.Equal("\"billing@customer.test\"", json);
        Assert.Equal(email, JsonSerializer.Deserialize<EmailAddress>(json));
        Assert.True(EmailAddress.IsValid("billing@customer.test"));
        Assert.False(EmailAddress.IsValid("not-an-email"));

        var invalid = JsonSerializer.Deserialize<EmailAddress>("\"not-an-email\"");
        Assert.Equal("not-an-email", invalid.Value);
    }

    [Fact]
    public void InvoiceSerializesValueObjectsWithinAnEntity()
    {
        var invoice = new Invoice
        {
            Id = new InvoiceId(Guid.Parse("019ab7b0-11e0-7e9e-87a4-f8f4c4d3f1a2")),
            TenantId = new TenantId(Guid.Parse("019ab7b0-11e0-7e9e-87a4-f8f4c4d3f1a3")),
            NetAmount = Money.From(100m),
            TaxAmount = Money.From(25.5m),
            TotalAmount = Money.From(125.5m),
            CreatedAt = DateTimeOffset.UnixEpoch,
            UpdatedAt = DateTimeOffset.UnixEpoch,
        };

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(invoice));

        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty(nameof(Invoice.Id)).ValueKind);
        Assert.Equal("100.00", json.RootElement.GetProperty(nameof(Invoice.NetAmount)).GetString());
    }
}
