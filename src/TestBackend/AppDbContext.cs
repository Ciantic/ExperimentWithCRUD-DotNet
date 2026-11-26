using InvoiceService;
using Microsoft.EntityFrameworkCore;

namespace TestBackend;

/// <summary>
/// Application context that composes the model fragments owned by the hosted
/// services. Each service supplies mappings; this context owns the lifetime.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.ApplyInvoiceServiceModel();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyInvoiceServiceModel();
    }
}
