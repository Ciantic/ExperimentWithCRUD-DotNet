using Common.Batching;
using InvoiceService;
using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using UserService;

namespace TestBackend;

/// <summary>
/// Application context. It derives from <see cref="UserDbContext"/> so the
/// Identity/tenant model is shared, and composes the invoicing model through
/// <see cref="IInvoiceDbContext"/>. One context therefore maps the whole
/// database, which keeps <c>EnsureCreated</c> and the generated DDL coherent.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : UserDbContext(options), IInvoiceDbContext, IBatchDbContext
{
    // Tenants comes from UserDbContext, which already satisfies the contract member.
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Seller> Sellers => Set<Seller>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceRow> InvoiceRows => Set<InvoiceRow>();

    public DbSet<InvoiceSent> InvoiceSents => Set<InvoiceSent>();

    public DbSet<InvoiceRowSent> InvoiceRowSents => Set<InvoiceRowSent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        IInvoiceDbContext.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        IInvoiceDbContext.ConfigureModel(builder);
    }
}
