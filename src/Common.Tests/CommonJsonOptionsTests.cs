using System.Text.Json;
using Common.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace Common.Tests;

public sealed class CommonJsonOptionsTests
{
    [Fact]
    public void ExplicitNullIsRejectedForNonNullableReferenceMembers()
    {
        var exception = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Contract>("{\"name\": null}", CommonJsonOptions.Default));

        Assert.Contains("'name'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExplicitNullIsRejectedForNonNullableCollections()
    {
        Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Contract>(
                "{\"name\": \"Ada\", \"tags\": null}",
                CommonJsonOptions.Default));
    }

    [Fact]
    public void ExplicitNullIsAcceptedForNullableMembers()
    {
        var contract = JsonSerializer.Deserialize<Contract>(
            "{\"name\": \"Ada\", \"note\": null}",
            CommonJsonOptions.Default);

        Assert.Null(contract!.Note);
    }

    [Fact]
    public void MissingOptionalMembersKeepTheirInitializer()
    {
        var contract = JsonSerializer.Deserialize<Contract>("{\"name\": \"Ada\"}", CommonJsonOptions.Default);

        Assert.Empty(contract!.Tags);
    }

    [Fact]
    public void ApplyToCopiesTheSharedSettingsOntoAHostOwnedInstance()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        CommonJsonOptions.ApplyTo(options);

        Assert.Equal(CommonJsonOptions.Default.DefaultIgnoreCondition, options.DefaultIgnoreCondition);
        Assert.True(options.RespectNullableAnnotations);
        Assert.Same(CommonJsonOptions.Default.TypeInfoResolver, options.TypeInfoResolver);
        Assert.False(options.WriteIndented);
        Assert.Equal(
            """{"name":"Ada","tags":[]}""",
            JsonSerializer.Serialize(new Contract { Name = "Ada" }, options));
    }

    [Fact]
    public void AddCommonJsonAppliesThePolicyWithoutAControllerModule()
    {
        var services = new ServiceCollection();

        services.AddCommonJson();

        using var provider = services.BuildServiceProvider();
        var mvcOptions = provider.GetRequiredService<IOptions<MvcJsonOptions>>().Value.JsonSerializerOptions;
        var httpOptions = provider.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;

        Assert.True(mvcOptions.RespectNullableAnnotations);
        Assert.Equal(System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, mvcOptions.DefaultIgnoreCondition);
        Assert.True(httpOptions.RespectNullableAnnotations);
        Assert.Equal(System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, httpOptions.DefaultIgnoreCondition);
    }

    private sealed record Contract
    {
        public required string Name { get; init; }

        public string? Note { get; init; }

        public List<string> Tags { get; init; } = [];
    }
}
