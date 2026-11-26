using Common;
using InvoiceService.Controllers;
using InvoiceService.Models;
using InvoiceService.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PgTestServer;
using UserService.Models;

namespace InvoiceService.Tests;

public sealed class InvoicePatchControllerTests
{
    [Fact]
    public async Task PatchAsyncUpdatesOnlySuppliedFields()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var invoice = await SeedInvoiceAsync(context, "INV-001");

        var controller = new InvoicePatchController(context);
        var result = await controller.PatchAsync(
            [
                new InvoicePatch
                {
                    Id = invoice.Id,
                    TenantId = invoice.TenantId,
                    Version = invoice.Version,
                    Number = new Set<string?>("INV-002"),
                    Notes = new Set<string?>("Patched"),
                },
            ],
            CancellationToken.None);

        Assert.IsType<NoContentResult>(result);

        context.ChangeTracker.Clear();
        var updated = await context.Invoices
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == invoice.Id);

        Assert.Equal("INV-002", updated.Number);
        Assert.Equal("Patched", updated.Notes);
        Assert.Null(updated.CustomerId);
        Assert.Equal(1, updated.Version);
    }

    [Fact]
    public async Task PatchAsyncRejectsVersionConflict()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var invoice = await SeedInvoiceAsync(context, "INV-001");

        var controller = new InvoicePatchController(context);
        var result = await controller.PatchAsync(
            [
                new InvoicePatch
                {
                    Id = invoice.Id,
                    TenantId = invoice.TenantId,
                    Version = invoice.Version + 1,
                    Number = new Set<string?>("INV-002"),
                },
            ],
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);

        context.ChangeTracker.Clear();
        var unchanged = await context.Invoices
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == invoice.Id);

        Assert.Equal("INV-001", unchanged.Number);
    }

    [Fact]
    public async Task PatchAsyncDoesNotMatchAnInvoiceFromAnotherTenant()
    {
        await using var testContext = await CreateContextAsync();
        var context = testContext.Context;
        var invoice = await SeedInvoiceAsync(context, "INV-001");

        var controller = new InvoicePatchController(context);
        var result = await controller.PatchAsync(
            [
                new InvoicePatch
                {
                    Id = invoice.Id,
                    TenantId = TenantId.New(),
                    Version = invoice.Version,
                    Number = new Set<string?>("INV-002"),
                },
            ],
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    private static async Task<TestContext> CreateContextAsync()
    {
        var server = await PgtestServer.StartAsync();
        var dataSource = await server.DatabaseAsync();

        var options = new DbContextOptionsBuilder<InvoiceDbContext>()
            .UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0))
            .Options;

        var context = new InvoiceDbContext(options);
        await context.Database.EnsureCreatedAsync();
        await context.Database.ExecuteSqlRawAsync(InvoiceTriggers.CreateSql);

        return new TestContext(dataSource, context);
    }

    private static async Task<Invoice> SeedInvoiceAsync(InvoiceDbContext context, string number)
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = new Tenant
        {
            Id = TenantId.New(),
            Name = "Test tenant",
        };

        var invoice = new Invoice
        {
            Id = InvoiceId.New(),
            TenantId = tenant.Id,
            Number = number,
            CreatedAt = now,
            UpdatedAt = now,
        };

        context.Tenants.Add(tenant);
        context.Invoices.Add(invoice);
        await context.SaveChangesAsync();

        return invoice;
    }

    private sealed class TestContext(NpgsqlDataSource dataSource, InvoiceDbContext context)
        : IAsyncDisposable
    {
        public InvoiceDbContext Context { get; } = context;

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await dataSource.DisposeAsync();
        }
    }
}
