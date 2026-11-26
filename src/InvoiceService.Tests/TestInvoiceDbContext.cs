using InvoiceService;
using Microsoft.EntityFrameworkCore;

namespace InvoiceService.Tests;

/// <summary>Minimal host context that composes the invoicing model, like an application would.</summary>
internal sealed class TestInvoiceDbContext(DbContextOptions<TestInvoiceDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => configurationBuilder.ApplyInvoiceServiceModel();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyInvoiceServiceModel();
}
