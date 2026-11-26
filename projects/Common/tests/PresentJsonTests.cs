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
        var original = new Patch { Name = new Set<string>("Ada") };

        var json = JsonSerializer.Serialize(original, CommonJsonOptions.Default);
        var deserialized = JsonSerializer.Deserialize<Patch>(json, CommonJsonOptions.Default);

        Assert.Contains("\"name\": \"Ada\"", json, StringComparison.Ordinal);
        Assert.Equal("Ada", Assert.IsType<Set<string>>(deserialized!.Name.Value).Value);
    }

    [Fact]
    public void NullPropertiesSerializeAndDeserializeAsNull()
    {
        var original = new Patch { Name = new Null() };

        var json = JsonSerializer.Serialize(original, CommonJsonOptions.Default);
        var deserialized = JsonSerializer.Deserialize<Patch>(json, CommonJsonOptions.Default);

        Assert.Contains("\"name\": null", json, StringComparison.Ordinal);
        Assert.IsType<Null>(deserialized!.Name.Value);
    }

    private sealed record Patch
    {
        public Present<string> Name { get; init; }
    }
}
