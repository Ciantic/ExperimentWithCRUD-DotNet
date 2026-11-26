using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using UserService.Models;
using UserService.Persistence;

namespace InvoiceService;

/// <summary>
/// EF model fragment owned by the invoicing service. The service ships no
/// <see cref="DbContext"/>; hosts compose this model into their own context.
/// </summary>
public static class InvoiceModelExtensions
{
    /// <summary>Registers the invoicing entity types and their mappings.</summary>
    public static ModelBuilder ApplyInvoiceServiceModel(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Tenant is owned by UserService; the invoice tables reference its key.
        modelBuilder.Entity<Tenant>();
        modelBuilder.ApplyConfiguration(new TenantConfiguration());

        modelBuilder.Entity<Customer>();
        modelBuilder.Entity<Seller>();
        modelBuilder.Entity<Invoice>();
        modelBuilder.Entity<InvoiceRow>();

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InvoiceModelExtensions).Assembly);

        return modelBuilder;
    }

    /// <summary>Registers the invoicing value-object conversions.</summary>
    public static ModelConfigurationBuilder ApplyInvoiceServiceModel(
        this ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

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

        return configurationBuilder;
    }
}
