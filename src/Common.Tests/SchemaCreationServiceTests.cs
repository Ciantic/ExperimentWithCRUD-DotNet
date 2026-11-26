using Common.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Tests;

public sealed class SchemaCreationServiceTests
{
    [Fact]
    public void ScriptsKeepRegistrationOrder()
    {
        var service = new SchemaCreationService(
            [new SqlSchemaScript("select 1"), new SqlSchemaScript("select 2")]);

        Assert.Equal(["select 1", "select 2"], service.Scripts.Select(script => script.Sql));
    }

    [Fact]
    public void ScriptsRunByOrderThenRegistrationOrder()
    {
        var service = new SchemaCreationService(
        [
            new SqlSchemaScript("third", order: 10),
            new SqlSchemaScript("first", order: -10),
            new SqlSchemaScript("second", order: 10),
        ]);

        Assert.Equal(
            ["first", "third", "second"],
            service.Scripts.Select(script => script.Sql));
    }

    [Fact]
    public void BuilderCollectsScriptsFromMultipleContributors()
    {
        var services = new ServiceCollection();

        services.AddSchemaCreation().AddScript("select 1");
        services.AddSchemaCreation().AddScript("select 2", order: -1);

        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<SchemaCreationService>();

        Assert.Equal(["select 2", "select 1"], service.Scripts.Select(script => script.Sql));
    }

    [Fact]
    public void EmptyScriptIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new SqlSchemaScript(" "));
    }
}
