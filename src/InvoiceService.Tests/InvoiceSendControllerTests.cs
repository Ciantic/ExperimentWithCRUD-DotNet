using Common.Persistence;
using InvoiceService.Controllers;
using InvoiceService.Errors;
using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PgTestServer;
using UserService.Models;

namespace InvoiceService.Tests;

public sealed class InvoiceSendControllerTests
{
    [Fact]
    public async Task SendAsyncReturnsNotFoundWhenInvoiceDoesNotExist()
    {
        await using var harness = await CreateHarnessAsync();
        var controller = new InvoiceSendController(harness.Db);

        await Assert.ThrowsAsync<InvoiceNotFoundException>(
            () => controller.SendAsync(InvoiceId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task SendAsyncReturnsBadRequestWhenRequiredFieldsAreMissing()
    {
        await using var harness = await CreateHarnessAsync();
        var tenant = new Tenant { Id = TenantId.New(), Name = "Acme" };
        var invoice = new Invoice
        {
            Id = InvoiceId.New(),
            TenantId = tenant.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        harness.Db.Tenants.Add(tenant);
        harness.Db.Invoices.Add(invoice);
        await harness.Db.SaveChangesAsync();

        var controller = new InvoiceSendController(harness.Db);
        var ex = await Assert.ThrowsAsync<InvoiceIncompleteException>(
            () => controller.SendAsync(invoice.Id, CancellationToken.None));
        Assert.Equal("Invoice customer is required.", ex.Message);
    }

    [Fact]
    public async Task SendAsyncStoresInvoiceSentSnapshotAndReturnsConflictOnDuplicate()
    {
        await using var harness = await CreateHarnessAsync();
        var tenantId = TenantId.New();
        var customerId = CustomerId.New();
        var sellerId = SellerId.New();
        var invoiceId = InvoiceId.New();
        var now = DateTimeOffset.UtcNow;

        harness.Db.Tenants.Add(new Tenant { Id = tenantId, Name = "Acme" });
        harness.Db.Customers.Add(new Customer
        {
            Id = customerId,
            TenantId = tenantId,
            Name = "Buyer Oy",
            Email = new EmailAddress("billing@buyer.example"),
            Address = "Example Street 1",
            BusinessId = "1234567-8",
            CreatedAt = now,
            UpdatedAt = now,
        });
        harness.Db.Sellers.Add(new Seller
        {
            Id = sellerId,
            TenantId = tenantId,
            Name = "Seller Oy",
            BusinessId = "8765432-1",
            CreatedAt = now,
            UpdatedAt = now,
        });
        harness.Db.Invoices.Add(new Invoice
        {
            Id = invoiceId,
            TenantId = tenantId,
            Number = "INV2026001",
            CustomerId = customerId,
            SellerId = sellerId,
            Language = new LanguageCode("fi"),
            IssueDate = new DateOnly(2026, 11, 29),
            DueDate = new DateOnly(2026, 12, 13),
            Notes = "Thank you",
            CreatedAt = now,
            UpdatedAt = now,
            Rows =
            [
                new InvoiceRow
                {
                    Id = InvoiceRowId.New(),
                    TenantId = tenantId,
                    InvoiceId = invoiceId,
                    Description = "Consulting",
                    Quantity = 2m,
                    Unit = "h",
                    UnitPrice = new Money(100m),
                    TaxRate = new TaxRate(0.255m),
                    CreatedAt = now,
                    UpdatedAt = now,
                },
            ],
        });
        await harness.Db.SaveChangesAsync();

        var controller = new InvoiceSendController(harness.Db);
        var result = await controller.SendAsync(invoiceId, CancellationToken.None);

        var created = Assert.IsType<CreatedResult>(result);
        var sentId = Assert.IsType<InvoiceSentId>(created.Value);

        var saved = await harness.Db.InvoiceSents
            .AsNoTracking()
            .Include(x => x.Rows)
            .SingleAsync(x => x.Id == sentId);

        Assert.Equal("INV2026001", saved.Number);
        Assert.Equal("Buyer Oy", saved.CustomerName);
        Assert.Equal("Seller Oy", saved.SellerName);
        Assert.Equal(new Money(200m), saved.NetAmount);
        Assert.Equal(new Money(51m), saved.TaxAmount);
        Assert.Equal(new Money(251m), saved.TotalAmount);
        var row = Assert.Single(saved.Rows);
        Assert.Equal("Consulting", row.Description);
        Assert.Equal(new Money(200m), row.NetAmount);
        Assert.Equal(new Money(51m), row.TaxAmount);
        Assert.Equal(new Money(251m), row.TotalAmount);

        await Assert.ThrowsAsync<InvoiceAlreadySentException>(
            () => controller.SendAsync(invoiceId, CancellationToken.None));
    }

    private static async Task<TestHarness> CreateHarnessAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();

        var services = new ServiceCollection();
        services.AddInvoiceService<TestInvoiceDbContext>();
        services.AddDbContext<TestInvoiceDbContext>(options =>
            options.UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0)));

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TestInvoiceDbContext>();
        var schema = scope.ServiceProvider.GetRequiredService<SchemaCreationService>();
        await schema.EnsureCreatedAsync(db.Database);

        return new TestHarness(provider, scope, dataSource, db);
    }

    private sealed class TestHarness(
        ServiceProvider provider,
        AsyncServiceScope scope,
        Npgsql.NpgsqlDataSource dataSource,
        TestInvoiceDbContext db) : IAsyncDisposable
    {
        public TestInvoiceDbContext Db { get; } = db;

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
            await dataSource.DisposeAsync();
        }
    }
}
