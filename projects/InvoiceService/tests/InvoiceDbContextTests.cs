using Microsoft.EntityFrameworkCore;
using PgTestServer;

namespace InvoiceService.Tests;

public sealed class InvoiceDbContextTests
{
    [Fact]
    public async Task EnsureCreatedCreatesTheModel()
    {
        var server = await PgtestServer.StartAsync();
        await using var dataSource = await server.DatabaseAsync();

        var options = new DbContextOptionsBuilder<InvoiceDbContext>()
            .UseNpgsql(dataSource, npgsql => npgsql.SetPostgresVersion(18, 0))
            .Options;

        await using var db = new InvoiceDbContext(options);

        Assert.True(await db.Database.EnsureCreatedAsync());

        await using var command = dataSource.CreateCommand(
            "SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_name = 'Customers')");
        Assert.True((bool?)await command.ExecuteScalarAsync());
    }
}
