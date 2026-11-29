using Common.Authorization;
using InvoiceService.Models;
using InvoiceService.Primitives;
using Microsoft.AspNetCore.Identity;
using UserService.Models;

namespace MockData;

public sealed record MockDataSet
{
    public required Tenant[] Tenants { get; init; }

    public required User[] Users { get; init; }

    public required IdentityUserClaim<Guid>[] UserClaims { get; init; }

    public required Membership[] Memberships { get; init; }

    public required Seller[] Sellers { get; init; }

    public required Customer[] Customers { get; init; }

    public required Invoice[] Invoices { get; init; }
}

/// <summary>Creates the mock aggregate data used by seeds and development tools.</summary>
public static class MockDataFactory
{
    public const string DefaultPassword = "Password123!";

    public static MockDataSet Create(DateTimeOffset? timestamp = null)
    {
        var now = timestamp ?? DateTimeOffset.UtcNow;
        var passwordHasher = new PasswordHasher<User>();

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
            SecurityStamp = Guid.CreateVersion7().ToString(),
            ConcurrencyStamp = Guid.CreateVersion7().ToString(),
        };
        alice.PasswordHash = passwordHasher.HashPassword(alice, DefaultPassword);

        var bob = new User
        {
            Id = Guid.CreateVersion7(),
            UserName = "bob@acme.test",
            NormalizedUserName = "BOB@ACME.TEST",
            Email = "bob@acme.test",
            NormalizedEmail = "BOB@ACME.TEST",
            EmailConfirmed = true,
            DisplayName = "Bob",
            SecurityStamp = Guid.CreateVersion7().ToString(),
            ConcurrencyStamp = Guid.CreateVersion7().ToString(),
        };
        bob.PasswordHash = passwordHasher.HashPassword(bob, DefaultPassword);

        // Global permissions are user claims and apply in every tenant. Alice is
        // the global admin; Bob only gets tenant-scoped permissions through his
        // memberships.
        var userClaims = new List<IdentityUserClaim<Guid>>
        {
            CreatePermissionClaim(alice.Id, Permissions.Patch<Invoice>()),
            CreatePermissionClaim(alice.Id, Permissions.Insert<Invoice>()),
            CreatePermissionClaim(alice.Id, Permissions.Insert<InvoiceRow>()),
            CreatePermissionClaim(alice.Id, Permissions.Query<Invoice>()),
            CreatePermissionClaim(alice.Id, Permissions.Query<InvoiceRow>()),
            CreatePermissionClaim(alice.Id, Permissions.Query<Customer>()),
        };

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
            Email = EmailAddress.From("billing@customer.test"),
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
            NetAmount = Money.From(1_700m),
            TaxAmount = Money.From(433.5m),
            TotalAmount = Money.From(2_133.5m),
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
                    NetAmount = Money.From(1_200m),
                    TaxAmount = Money.From(306m),
                    TotalAmount = Money.From(1_506m),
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
                    NetAmount = Money.From(500m),
                    TaxAmount = Money.From(127.5m),
                    TotalAmount = Money.From(627.5m),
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
            NetAmount = Money.From(450m),
            TaxAmount = Money.From(114.75m),
            TotalAmount = Money.From(564.75m),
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
                    NetAmount = Money.From(450m),
                    TaxAmount = Money.From(114.75m),
                    TotalAmount = Money.From(564.75m),
                    CreatedAt = now,
                    UpdatedAt = now,
                },
            ],
        };

        return new MockDataSet
        {
            Tenants = [acme, globex],
            Users = [alice, bob],
            UserClaims = [.. userClaims],
            Memberships =
            [
                // Tenant permissions live on the membership, so the same user can
                // hold different permissions in different tenants.
                new Membership
                {
                    UserId = alice.Id,
                    TenantId = acme.Id,
                    Permissions = [Permissions.Patch<Invoice>(), Permissions.Insert<Invoice>()],
                },
                new Membership
                {
                    UserId = bob.Id,
                    TenantId = acme.Id,
                    Permissions = [Permissions.Patch<Invoice>()],
                },
                new Membership
                {
                    UserId = bob.Id,
                    TenantId = globex.Id,
                    Permissions = [Permissions.Insert<Invoice>()],
                },
            ],
            Sellers = [seller],
            Customers = [customer],
            Invoices = [firstInvoice, secondInvoice],
        };
    }

    private static IdentityUserClaim<Guid> CreatePermissionClaim(Guid userId, string permission) =>
        new()
        {
            UserId = userId,
            ClaimType = Permissions.ClaimType,
            ClaimValue = permission,
        };
}
