using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InvoiceService.Tests;

public sealed class InvoiceServiceRegistrationTests
{
    private const string ConnectionString =
        "Host=localhost;Database=test;Username=postgres;Password=postgres";

    [Fact]
    public void AddInvoiceServiceRegistersTheNpgsqlContext()
    {
        var services = new ServiceCollection();

        services.AddInvoiceService(ConnectionString);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<InvoiceDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", dbContext.Database.ProviderName);
    }

    [Fact]
    public void AddInvoiceServiceRegistersTheApiControllers()
    {
        var services = new ServiceCollection();

        services.AddInvoiceService(ConnectionString);

        using var provider = services.BuildServiceProvider();
        var parts = provider.GetRequiredService<ApplicationPartManager>().ApplicationParts;

        Assert.Contains(parts, part =>
            part is AssemblyPart assemblyPart && assemblyPart.Assembly == typeof(InvoiceDbContext).Assembly);
    }
}
