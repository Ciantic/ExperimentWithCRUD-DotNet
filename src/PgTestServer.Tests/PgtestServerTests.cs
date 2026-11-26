using PgTestServer;

namespace PgTestServer.Tests;

public sealed class PgtestServerTests
{
    [Fact]
    public async Task ServesQueries()
    {
        var server = await PgtestServer.StartAsync();
        await using var db = await server.DatabaseAsync();

        await using (var select = db.CreateCommand("SELECT 1"))
        {
            Assert.Equal(1, (int)(await select.ExecuteScalarAsync())!);
        }

        await using (var create = db.CreateCommand("CREATE TABLE widget (name TEXT NOT NULL)"))
        {
            await create.ExecuteNonQueryAsync();
        }

        await using var insert = db.CreateCommand("INSERT INTO widget (name) VALUES (@name) RETURNING name");
        insert.Parameters.AddWithValue("name", "Thingie");
        Assert.Equal("Thingie", (string?)await insert.ExecuteScalarAsync());
    }

    [Fact]
    public async Task ReusesOneContainer()
    {
        var first = await PgtestServer.StartAsync();
        var second = await PgtestServer.StartAsync();

        Assert.Equal(first.Port, second.Port);
    }

    [Fact]
    public async Task DatabasesAreIsolated()
    {
        var server = await PgtestServer.StartAsync();
        await using var first = await server.DatabaseAsync();
        await using var second = await server.DatabaseAsync();

        await using (var create = first.CreateCommand("CREATE TABLE widget (name TEXT NOT NULL)"))
        {
            await create.ExecuteNonQueryAsync();
        }

        await using var lookup = second.CreateCommand("SELECT to_regclass('widget')::text");
        var table = await lookup.ExecuteScalarAsync();
        Assert.True(table is null or DBNull);
    }

    [Fact]
    public async Task RunsPostgres18()
    {
        var server = await PgtestServer.StartAsync();
        await using var db = await server.DatabaseAsync();

        await using var version = db.CreateCommand("SHOW server_version");
        Assert.StartsWith("18", (string?)await version.ExecuteScalarAsync());
    }
}
