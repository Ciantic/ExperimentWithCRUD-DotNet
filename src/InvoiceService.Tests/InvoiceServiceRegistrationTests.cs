using Common.Persistence;
using InvoiceService;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceService.Tests;

public sealed class InvoiceServiceRegistrationTests
{
    [Fact]
    public void AddInvoiceServiceDoesNotRegisterADbContext()
    {
        var services = new ServiceCollection();

        services.AddInvoiceService<TestInvoiceDbContext>();

        Assert.DoesNotContain(services, descriptor => typeof(DbContext).IsAssignableFrom(descriptor.ServiceType));
    }

    [Fact]
    public void AddInvoiceServiceRegistersTheApiControllers()
    {
        var services = new ServiceCollection();

        services.AddInvoiceService<TestInvoiceDbContext>();

        using var provider = services.BuildServiceProvider();
        var parts = provider.GetRequiredService<ApplicationPartManager>().ApplicationParts;

        Assert.Contains(parts, part =>
            part is AssemblyPart assemblyPart && assemblyPart.Assembly == typeof(IInvoiceDbContext).Assembly);
    }

    [Fact]
    public void AddInvoiceServiceRegistersTheInvoiceTriggersAsASchemaScript()
    {
        var services = new ServiceCollection();

        services.AddInvoiceService<TestInvoiceDbContext>();

        using var provider = services.BuildServiceProvider();
        var script = Assert.Single(provider.GetRequiredService<SchemaCreationService>().Scripts);

        Assert.Contains("invoice_row_amounts", script.Sql, StringComparison.Ordinal);
    }
}
