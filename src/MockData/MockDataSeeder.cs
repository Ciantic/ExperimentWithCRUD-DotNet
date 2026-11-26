using InvoiceService.Models;
using Microsoft.EntityFrameworkCore;
using UserService;

namespace MockData;

/// <summary>Inserts a small set of mock tenants, users, customers and invoices.</summary>
public static class MockDataSeeder
{
    /// <param name="invoices">
    /// Context that maps the invoicing model, for example the host's application context.
    /// </param>
    public static async Task SeedAsync(
        UserDbContext users,
        DbContext invoices,
        CancellationToken cancellationToken = default)
    {
        var data = MockDataFactory.Create();

        users.Tenants.AddRange(data.Tenants);
        users.Users.AddRange(data.Users);
        users.Memberships.AddRange(data.Memberships);

        await users.SaveChangesAsync(cancellationToken);

        invoices.Set<Seller>().AddRange(data.Sellers);
        invoices.Set<Customer>().AddRange(data.Customers);
        invoices.Set<Invoice>().AddRange(data.Invoices);
        await invoices.SaveChangesAsync(cancellationToken);
    }
}
