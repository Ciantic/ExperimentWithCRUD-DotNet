using System.Text.Json;
using Common.Serialization;

namespace Common.Tests;

public sealed class PresentJsonTests
{
    [Fact]
    public void AbsentPropertiesAreOmittedAndDeserializedAsAbsent()
    {
        var original = new Patch { Name = new Absent() };

        var json = JsonSerializer.Serialize(original, CommonJsonOptions.Default);
        var deserialized = JsonSerializer.Deserialize<Patch>(json, CommonJsonOptions.Default);

        Assert.Equal("{}", json.Trim());
        Assert.IsType<Absent>(deserialized!.Name.Value);
    }

    [Fact]
    public void SetPropertiesSerializeAndDeserializeAsTheirValue()
    {
        var original = new Patch { Name = new Value<string?>("Ada") };

        var json = JsonSerializer.Serialize(original, CommonJsonOptions.Default);
        var deserialized = JsonSerializer.Deserialize<Patch>(json, CommonJsonOptions.Default);

        Assert.Contains("\"name\": \"Ada\"", json, StringComparison.Ordinal);
        Assert.Equal("Ada", Assert.IsType<Value<string>>(deserialized!.Name.Value).Content);
    }

    [Fact]
    public void NullPropertiesSerializeAndDeserializeAsSetOfNull()
    {
        var original = new Patch { Name = new Value<string?>(null) };

        var json = JsonSerializer.Serialize(original, CommonJsonOptions.Default);
        var deserialized = JsonSerializer.Deserialize<Patch>(json, CommonJsonOptions.Default);

        Assert.Contains("\"name\": null", json, StringComparison.Ordinal);
        Assert.Null(Assert.IsType<Value<string?>>(deserialized!.Name.Value).Content);
    }

    [Fact]
    public void NullIsRejectedForNonNullableValueTypes()
    {
        Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<ValuePatch>(
                "{\"quantity\": null}",
                CommonJsonOptions.Default));
    }

    private sealed record Patch
    {
        public Present<string?> Name { get; init; }
    }

    private sealed record ValuePatch
    {
        public Present<int> Quantity { get; init; }
    }
}
