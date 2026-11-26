using System.Text.Json;
using System.Text.Json.Serialization;

namespace Common.Serialization;

public sealed class PresentJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType
        && typeToConvert.GetGenericTypeDefinition() == typeof(Present<>);

    public override JsonConverter CreateConverter(
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        var valueType = typeToConvert.GetGenericArguments()[0];
        var converterType = typeof(PresentJsonConverter<>).MakeGenericType(valueType);

        return (JsonConverter)Activator.CreateInstance(converterType)!;
    }
}

internal sealed class PresentJsonConverter<T> : JsonConverter<Present<T>>
{
    public override Present<T> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return new Null();
        }

        var value = JsonSerializer.Deserialize<T>(ref reader, options);
        return new Set<T>(value!);
    }

    public override void Write(
        Utf8JsonWriter writer,
        Present<T> value,
        JsonSerializerOptions options)
    {
        switch (value.Value)
        {
            case Set<T> set:
                JsonSerializer.Serialize(writer, set.Value, options);
                break;
            case Absent:
            case Null:
            case null:
                writer.WriteNullValue();
                break;
            default:
                throw new JsonException($"Unsupported {typeof(Present<T>).Name} value.");
        }
    }
}
