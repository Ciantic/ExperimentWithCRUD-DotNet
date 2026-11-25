using InvoiceService;
using InvoiceService.Models;
using InvoiceService.Primitives;
using UserService;
using UserService.Models;

namespace MockData;

/// <summary>Inserts a small set of mock tenants, users, customers and invoices.</summary>
public static class MockDataSeeder
{
    public static async Task SeedAsync(
        UserDbContext users,
        InvoiceDbContext invoices,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        var acme = new Tenant { Id = TenantId.New(), Name = "Acme Oy" };
        var globex = new Tenant { Id = TenantId.New(), Name = "Globex Oy" };

        var alice = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = "alice@acme.test",
            NormalizedUserName = "ALICE@ACME.TEST",
            Email = "alice@acme.test",
            NormalizedEmail = "ALICE@ACME.TEST",
            EmailConfirmed = true,
            DisplayName = "Alice",
        };

        var bob = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = "bob@acme.test",
            NormalizedUserName = "BOB@ACME.TEST",
            Email = "bob@acme.test",
            NormalizedEmail = "BOB@ACME.TEST",
            EmailConfirmed = true,
            DisplayName = "Bob",
        };

        users.Tenants.AddRange(acme, globex);
        users.Users.AddRange(alice, bob);
        users.Memberships.AddRange(
            new Membership { UserId = alice.Id, TenantId = acme.Id },
            new Membership { UserId = bob.Id, TenantId = acme.Id },
            new Membership { UserId = bob.Id, TenantId = globex.Id });

        await users.SaveChangesAsync(cancellationToken);

        var seller = new Seller
        {
            Id = SellerId.New(),
            TenantId = acme.Id,
            Name = "Acme Oy",
            BusinessId = "FI12345678",
            EInvoiceAddress = "003712345678",
            Language = LanguageCode.From("fi"),
            CreatedAt = now,
            UpdatedAt = now,
        };

        var customer = new Customer
        {
            Id = CustomerId.New(),
            TenantId = acme.Id,
            Name = "Customer Oy",
            Email = "billing@customer.test",
            Address = "Customer Street 1, 00100 Helsinki",
            BusinessId = "FI87654321",
            EInvoiceAddress = "003787654321",
            Language = LanguageCode.From("fi"),
            CreatedAt = now,
            UpdatedAt = now,
        };

        var firstInvoiceId = InvoiceId.New();
        var firstInvoice = new Invoice
        {
            Id = firstInvoiceId,
            TenantId = acme.Id,
            Number = "2026-0001",
            CustomerId = customer.Id,
            SellerId = seller.Id,
            Language = LanguageCode.From("fi"),
            IssueDate = DateOnly.FromDateTime(now.UtcDateTime),
            DueDate = DateOnly.FromDateTime(now.UtcDateTime.AddDays(14)),
            Notes = "Mock invoice",
            CreatedAt = now,
            UpdatedAt = now,
            Rows =
            [
                new InvoiceRow
                {
                    Id = InvoiceRowId.New(),
                    TenantId = acme.Id,
                    InvoiceId = firstInvoiceId,
                    Description = "Consulting",
                    Quantity = 10m,
                    Unit = "h",
                    UnitPrice = new Money(120m),
                    TaxRate = TaxRate.FromPercent(25.5m),
                    CreatedAt = now,
                    UpdatedAt = now,
                },
                new InvoiceRow
                {
                    Id = InvoiceRowId.New(),
                    TenantId = acme.Id,
                    InvoiceId = firstInvoiceId,
                    Description = "License",
                    Quantity = 1m,
                    Unit = "pcs",
                    UnitPrice = new Money(500m),
                    TaxRate = TaxRate.FromPercent(25.5m),
                    CreatedAt = now,
                    UpdatedAt = now,
                },
            ],
        };

        var secondInvoiceId = InvoiceId.New();
        var secondInvoice = new Invoice
        {
            Id = secondInvoiceId,
            TenantId = acme.Id,
            Number = "2026-0002",
            CustomerId = customer.Id,
            SellerId = seller.Id,
            Language = LanguageCode.From("fi"),
            IssueDate = DateOnly.FromDateTime(now.UtcDateTime),
            DueDate = DateOnly.FromDateTime(now.UtcDateTime.AddDays(14)),
            CreatedAt = now,
            UpdatedAt = now,
            Rows =
            [
                new InvoiceRow
                {
                    Id = InvoiceRowId.New(),
                    TenantId = acme.Id,
                    InvoiceId = secondInvoiceId,
                    Description = "Support",
                    Quantity = 5m,
                    Unit = "h",
                    UnitPrice = new Money(90m),
                    TaxRate = TaxRate.FromPercent(25.5m),
                    CreatedAt = now,
                    UpdatedAt = now,
                },
            ],
        };

        invoices.AddRange(seller, customer, firstInvoice, secondInvoice);
        await invoices.SaveChangesAsync(cancellationToken);
    }
}
