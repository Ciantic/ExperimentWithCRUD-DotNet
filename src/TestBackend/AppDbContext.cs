using InvoiceService;
using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using UserService.Models;

namespace TestBackend;

/// <summary>
/// Application context that composes the model fragments owned by the hosted
/// services. Each service supplies mappings; this context owns the lifetime.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IInvoiceDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Seller> Sellers => Set<Seller>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceRow> InvoiceRows => Set<InvoiceRow>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        IInvoiceDbContext.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        IInvoiceDbContext.ConfigureModel(modelBuilder);
    }
}
