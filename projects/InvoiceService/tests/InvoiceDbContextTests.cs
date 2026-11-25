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

        await using var command = dataSource.CreateCommand("SELECT to_regclass('customer')::text");
        Assert.Equal("customer", (string?)await command.ExecuteScalarAsync());
    }
}
