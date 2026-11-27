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
            if (default(T) is null)
            {
                return new Value<T>(default!);
            }

            throw new JsonException($"null is not a valid {typeof(T).Name} value.");
        }

        var value = JsonSerializer.Deserialize<T>(ref reader, options);
        return new Value<T>(value!);
    }

    public override void Write(
        Utf8JsonWriter writer,
        Present<T> value,
        JsonSerializerOptions options)
    {
        switch (value.Value)
        {
            case Value<T> supplied:
                JsonSerializer.Serialize(writer, supplied.Content, options);
                break;
            case Absent:
            case null:
                writer.WriteNullValue();
                break;
            default:
                throw new JsonException($"Unsupported {typeof(Present<T>).Name} value.");
        }
    }
}
