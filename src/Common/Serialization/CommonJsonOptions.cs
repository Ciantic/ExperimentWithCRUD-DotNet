using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Common.Serialization;

public static class CommonJsonOptions
{
    public static JsonSerializerOptions Default { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Interior nullability is erased at runtime, so without this a non-nullable member
        // would accept an explicit JSON null. `required` only rejects a missing property.
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { PresentJsonTypeInfo.Modify },
        },
    };

    /// <summary>
    /// Applies the shared behavioral settings to a host-owned options instance, such as
    /// ASP.NET Core's <c>JsonOptions.JsonSerializerOptions</c>. Presentation settings that
    /// do not apply to HTTP payloads (<see cref="JsonSerializerOptions.WriteIndented"/>)
    /// are left untouched.
    /// </summary>
    public static void ApplyTo(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.DefaultIgnoreCondition = Default.DefaultIgnoreCondition;
        options.RespectNullableAnnotations = Default.RespectNullableAnnotations;
        options.TypeInfoResolver = Default.TypeInfoResolver;
    }
}
