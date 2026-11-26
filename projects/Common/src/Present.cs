using System.Text.Json.Serialization;
using Common.Serialization;

namespace Common;

/// <summary>Represents a value that was explicitly supplied.</summary>
#pragma warning disable CA1716 // Set is the required name of this union case.
public sealed record Set<T>(T Value);
#pragma warning restore CA1716

/// <summary>Represents a value that was not supplied.</summary>
public sealed record Absent;

/// <summary>Represents a value that was explicitly supplied as null.</summary>
public sealed record Null;

/// <summary>
/// Represents a supplied value, an absent value, or an explicitly supplied null.
/// </summary>
[JsonConverter(typeof(PresentJsonConverterFactory))]
public union Present<T>(Set<T>, Absent, Null);
