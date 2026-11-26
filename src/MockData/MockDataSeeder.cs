using InvoiceService;
using UserService;

namespace MockData;

/// <summary>Inserts a small set of mock tenants, users, customers and invoices.</summary>
public static class MockDataSeeder
{
    public static async Task SeedAsync(
        UserDbContext users,
        InvoiceDbContext invoices,
        CancellationToken cancellationToken = default)
    {
        var data = MockDataFactory.Create();

        users.Tenants.AddRange(data.Tenants);
        users.Users.AddRange(data.Users);
        users.Memberships.AddRange(data.Memberships);

        await users.SaveChangesAsync(cancellationToken);

        invoices.Sellers.AddRange(data.Sellers);
        invoices.Customers.AddRange(data.Customers);
        invoices.Invoices.AddRange(data.Invoices);
        await invoices.SaveChangesAsync(cancellationToken);
    }
}
