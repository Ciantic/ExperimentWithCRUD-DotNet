using System.Text.Json.Serialization;
using Common.Serialization;

namespace Common;

/// <summary>Represents a value that was explicitly supplied.</summary>
public sealed record Value<T>(T Content);

/// <summary>Represents a value that was not supplied.</summary>
public sealed record Absent;

/// <summary>
/// Represents a supplied value or an absent value. An explicitly supplied null is
/// <c>Value&lt;T&gt;(null)</c> when <typeparamref name="T"/> is nullable.
/// </summary>
[JsonConverter(typeof(PresentJsonConverterFactory))]
public union Present<T>(Value<T>, Absent);
