using System.Text.Json.Serialization.Metadata;

namespace Common.Serialization;

internal static class PresentJsonTypeInfo
{
    public static void Modify(JsonTypeInfo typeInfo)
    {
        List<PresentProperty> presentProperties = [];

        foreach (var property in typeInfo.Properties)
        {
            if (!property.PropertyType.IsGenericType
                || property.PropertyType.GetGenericTypeDefinition() != typeof(Present<>))
            {
                continue;
            }

            var shouldSerialize = property.ShouldSerialize;
            property.ShouldSerialize = (containingObject, value) =>
                (shouldSerialize is null || shouldSerialize(containingObject, value))
                && !IsAbsent(value);

            if (property.Get is { } get && property.Set is { } set)
            {
                var absent = Activator.CreateInstance(property.PropertyType, new Absent())!;
                presentProperties.Add(new PresentProperty(get, set, absent));
            }
        }

        if (presentProperties.Count == 0)
        {
            return;
        }

        var onDeserialized = typeInfo.OnDeserialized;
        typeInfo.OnDeserialized = value =>
        {
            onDeserialized?.Invoke(value);

            foreach (var (get, set, absent) in presentProperties)
            {
                if (IsAbsent(get(value!)))
                {
                    set(value!, absent);
                }
            }
        };
    }

    private static bool IsAbsent(object? value)
    {
        if (value is null)
        {
            return false;
        }

        var unionValue = value.GetType().GetProperty("Value")?.GetValue(value);
        return unionValue is null or Absent;
    }

    private sealed record PresentProperty(
        Func<object, object?> Get,
        Action<object, object?> Set,
        object Absent);
}
