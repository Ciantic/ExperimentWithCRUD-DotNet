using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using UserService.Models;
using UserService.Persistence;

namespace InvoiceService;

/// <summary>
/// EF Core context for the <c>invoice</c> schema. Amounts, totals, timestamps
/// and <c>version</c> are maintained by database triggers, so they are mapped as
/// store-generated values rather than written by the application.
/// </summary>
public sealed class InvoiceDbContext(DbContextOptions<InvoiceDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Seller> Sellers => Set<Seller>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceRow> InvoiceRows => Set<InvoiceRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<CustomerId>().HaveConversion<CustomerIdConverter>();
        configurationBuilder.Properties<SellerId>().HaveConversion<SellerIdConverter>();
        configurationBuilder.Properties<InvoiceId>().HaveConversion<InvoiceIdConverter>();
        configurationBuilder.Properties<InvoiceRowId>().HaveConversion<InvoiceRowIdConverter>();

        configurationBuilder.Properties<Money>()
            .HaveConversion<MoneyConverter>()
            .HavePrecision(14, 2);

        configurationBuilder.Properties<TaxRate>()
            .HaveConversion<TaxRateConverter>()
            .HavePrecision(5, 4);

        configurationBuilder.Properties<LanguageCode>().HaveConversion<LanguageCodeConverter>();
        configurationBuilder.Properties<EmailAddress>().HaveConversion<EmailAddressConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InvoiceDbContext).Assembly);
        modelBuilder.ApplyConfiguration(new TenantConfiguration());
    }
}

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
