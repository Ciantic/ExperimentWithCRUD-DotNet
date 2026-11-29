using InvoiceService;
using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using UserService.Models;

namespace InvoiceService.Tests;

/// <summary>Minimal host context that composes the invoicing model, like an application would.</summary>
internal sealed class TestInvoiceDbContext(DbContextOptions<TestInvoiceDbContext> options)
    : DbContext(options), IInvoiceDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Seller> Sellers => Set<Seller>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceRow> InvoiceRows => Set<InvoiceRow>();

    public DbSet<InvoiceSent> InvoiceSents => Set<InvoiceSent>();

    public DbSet<InvoiceRowSent> InvoiceRowSents => Set<InvoiceRowSent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => IInvoiceDbContext.ConfigureConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => IInvoiceDbContext.ConfigureModel(modelBuilder);
}
