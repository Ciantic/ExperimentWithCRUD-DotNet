using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Diagnostics.CodeAnalysis;
using UserService.Models;
using UserService.Persistence;

namespace InvoiceService;

/// <summary>
/// Data-access surface and EF model fragment the invoicing services ship.
/// Services such as the generated controllers and <c>MockData</c> depend on this
/// interface, so a host owns the <c>DbContext</c> and composes the model.
/// </summary>
/// <remarks>
/// The DbSet properties make a host context declare the invoicing sets, so
/// forgetting them is a compile error. The model itself only exists once the host
/// calls <see cref="ConfigureConventions(ModelConfigurationBuilder)"/> and
/// <see cref="ConfigureModel(ModelBuilder)"/> from its context.
/// </remarks>
public interface IInvoiceDbContext
{
    /// <summary>Gets the tenant set. Tenants are owned by <c>UserService</c>.</summary>
    DbSet<Tenant> Tenants { get; }

    /// <summary>Gets the customer set.</summary>
    DbSet<Customer> Customers { get; }

    /// <summary>Gets the seller set.</summary>
    DbSet<Seller> Sellers { get; }

    /// <summary>Gets the invoice header set.</summary>
    DbSet<Invoice> Invoices { get; }

    /// <summary>Gets the invoice line set.</summary>
    DbSet<InvoiceRow> InvoiceRows { get; }

    /// <summary>Gets the sent invoice header set.</summary>
    DbSet<InvoiceSent> InvoiceSents { get; }

    /// <summary>Gets the sent invoice line set.</summary>
    DbSet<InvoiceRowSent> InvoiceRowSents { get; }

    /// <summary>Gets the entity set for <typeparamref name="TEntity"/>.</summary>
    // Named Set to match DbContext.Set<T>() so contexts implement it implicitly.
    [SuppressMessage(
        "Naming",
        "CA1716:Identifiers should not match keywords",
        Justification = "Mirrors the DbContext.Set<T>() member so contexts implement it implicitly.")]
    DbSet<TEntity> Set<TEntity>() where TEntity : class;

    /// <summary>Provides access to database-related information and operations.</summary>
    DatabaseFacade Database { get; }

    /// <summary>Saves pending changes to the database.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers the invoicing value-object conversions. Call from the host
    /// context's <c>ConfigureConventions</c> override.
    /// </summary>
    static void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<CustomerId>().HaveConversion<CustomerIdConverter>();
        configurationBuilder.Properties<SellerId>().HaveConversion<SellerIdConverter>();
        configurationBuilder.Properties<InvoiceId>().HaveConversion<InvoiceIdConverter>();
        configurationBuilder.Properties<InvoiceRowId>().HaveConversion<InvoiceRowIdConverter>();
        configurationBuilder.Properties<InvoiceSentId>().HaveConversion<InvoiceSentIdConverter>();
        configurationBuilder.Properties<InvoiceRowSentId>().HaveConversion<InvoiceRowSentIdConverter>();

        configurationBuilder.Properties<Money>()
            .HaveConversion<MoneyConverter>()
            .HavePrecision(14, 2);

        configurationBuilder.Properties<TaxRate>()
            .HaveConversion<TaxRateConverter>()
            .HavePrecision(5, 4);

        configurationBuilder.Properties<LanguageCode>().HaveConversion<LanguageCodeConverter>();
        configurationBuilder.Properties<EmailAddress>().HaveConversion<EmailAddressConverter>();
    }

    /// <summary>
    /// Registers the invoicing entity types and their mappings. Call from the
    /// host context's <c>OnModelCreating</c> override.
    /// </summary>
    static void ConfigureModel(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // Tenant is owned by UserService; the invoice tables reference its key.
        modelBuilder.Entity<Tenant>();
        modelBuilder.ApplyConfiguration(new TenantConfiguration());

        modelBuilder.Entity<Customer>();
        modelBuilder.Entity<Seller>();
        modelBuilder.Entity<Invoice>();
        modelBuilder.Entity<InvoiceRow>();
        modelBuilder.Entity<InvoiceSent>();
        modelBuilder.Entity<InvoiceRowSent>();

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IInvoiceDbContext).Assembly);
    }
}
