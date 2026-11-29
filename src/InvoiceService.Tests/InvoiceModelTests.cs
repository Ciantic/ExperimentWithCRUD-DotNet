using Common.Persistence;
using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PgTestServer;
using System.Diagnostics.CodeAnalysis;
using UserService.Models;

namespace InvoiceService.Tests;

public sealed class InvoiceModelTests
{
    [Fact]
    public void ConfigureModelRegistersTheInvoiceEntities()
    {
        using var db = CreateContext();
        var entities = db.Model.GetEntityTypes().Select(entity => entity.ClrType).ToArray();

        Assert.Contains(typeof(Tenant), entities);
        Assert.Contains(typeof(Customer), entities);
        Assert.Contains(typeof(Seller), entities);
        Assert.Contains(typeof(Invoice), entities);
        Assert.Contains(typeof(InvoiceRow), entities);
        Assert.Contains(typeof(InvoiceSent), entities);
        Assert.Contains(typeof(InvoiceRowSent), entities);
    }

    [Fact]
    public void ContractDbSetsResolveToTheMappedEntities()
    {
        using var db = CreateContext();

        var entityTypes = ContractEntityTypes(db);

        Assert.Equal(
            [
                typeof(Tenant),
                typeof(Customer),
                typeof(Seller),
                typeof(Invoice),
                typeof(InvoiceRow),
                typeof(InvoiceSent),
                typeof(InvoiceRowSent),
            ],
            entityTypes);
    }

    // Takes the interface on purpose: consumers only ever see it through the contract.
    [SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "The contract is the subject under test.")]
    private static Type[] ContractEntityTypes(IInvoiceDbContext contract) =>
    [
        contract.Tenants.EntityType.ClrType,
        contract.Customers.EntityType.ClrType,
        contract.Sellers.EntityType.ClrType,
        contract.Invoices.EntityType.ClrType,
        contract.InvoiceRows.EntityType.ClrType,
        contract.InvoiceSents.EntityType.ClrType,
        contract.InvoiceRowSents.EntityType.ClrType,
    ];

    private static TestInvoiceDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<TestInvoiceDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=postgres;Password=postgres")
            .Options);

    [Fact]
    public async Task SchemaCreationCreatesTheModelAndTriggers()
    {
        var server = await PgtestServer.StartAsync();
        await using var dataSource = await server.DatabaseAsync();

        var services = new ServiceCollection();
        services.AddInvoiceService<TestInvoiceDbContext>();
        services.AddDbContext<TestInvoiceDbContext>(options =>
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0)));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<TestInvoiceDbContext>();
        var schema = scope.ServiceProvider.GetRequiredService<SchemaCreationService>();

        Assert.True(await schema.EnsureCreatedAsync(db.Database));

        await using var command = dataSource.CreateCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_name = 'Customers')");
        Assert.True((bool?)await command.ExecuteScalarAsync());

        await using var triggerCommand = dataSource.CreateCommand(
            """
            SELECT count(*)::int FROM pg_trigger
            WHERE tgname IN ('invoice_totals', 'invoice_row_amounts', 'invoice_row_totals', 'invoice_sent_row_amounts')
            """);
        Assert.Equal(4, (int)(await triggerCommand.ExecuteScalarAsync())!);
    }
}
