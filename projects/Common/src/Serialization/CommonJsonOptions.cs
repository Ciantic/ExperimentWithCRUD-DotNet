using System.Text.Json;
using System.Text.Json.Serialization;

namespace Common.Serialization;

public static class CommonJsonOptions
{
    public static JsonSerializerOptions Default { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
