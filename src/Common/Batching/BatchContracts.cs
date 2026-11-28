using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Common.Batching;

/// <summary>
/// Supported values for <see cref="BatchEntry.Kind"/> and <see cref="BatchEntryResult.Kind"/>.
/// </summary>
public static class BatchEntryKind
{
    /// <summary>A single HTTP request operation.</summary>
    public const string Request = "request";

    /// <summary>A transactional group of child operations (uses a savepoint when nested).</summary>
    public const string Transaction = "transaction";
}

/// <summary>
/// An entry in a <c>POST /api/batch</c> request array: either a single HTTP request
/// (<c>kind</c> omitted or <c>"request"</c>) or a transaction block (<c>kind: "transaction"</c>).
/// </summary>
public sealed record BatchEntry : IValidatableObject
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "POST",
        "PUT",
        "PATCH",
        "DELETE",
    };

    /// <summary>Optional caller-assigned identifier echoed back in the corresponding result.</summary>
    public string? Id { get; init; }

    /// <summary>Entry kind: <c>"request"</c> (default when omitted) or <c>"transaction"</c>.</summary>
    public string? Kind { get; init; }

    /// <summary>HTTP method (GET, POST, PUT, PATCH, DELETE). Required for request entries.</summary>
    public string? Method { get; init; }

    /// <summary>Relative request path, optionally including a query string. Required for request entries.</summary>
    public string? Path { get; init; }

    /// <summary>Optional JSON request body (for request entries).</summary>
    public JsonElement? Body { get; init; }

    /// <summary>Ordered child entries executed inside this transaction (required for transaction entries).</summary>
    public IReadOnlyList<BatchEntry>? Operations { get; init; }

    /// <summary>
    /// For nested transactions: when <see langword="true"/>, rolling back this transaction also
    /// stops and rolls back the enclosing transaction. Defaults to <see langword="false"/>
    /// (only this savepoint rolls back and the outer transaction continues).
    /// </summary>
    public bool AbortParentOnFailure { get; init; }

    /// <summary>Gets whether this entry represents a transaction block.</summary>
    [JsonIgnore]
    public bool IsTransaction =>
        string.Equals(Kind, BatchEntryKind.Transaction, StringComparison.OrdinalIgnoreCase);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var isRequest = string.IsNullOrWhiteSpace(Kind)
            || string.Equals(Kind, BatchEntryKind.Request, StringComparison.OrdinalIgnoreCase);

        if (!isRequest && !IsTransaction)
        {
            yield return new ValidationResult(
                $"Unsupported batch entry kind '{Kind}'. Allowed values: '{BatchEntryKind.Request}', '{BatchEntryKind.Transaction}'.",
                [nameof(Kind)]);
            yield break;
        }

        if (IsTransaction)
        {
            if (Operations is null || Operations.Count == 0)
            {
                yield return new ValidationResult(
                    "Transaction entries must contain at least one operation.",
                    [nameof(Operations)]);
            }

            if (!string.IsNullOrWhiteSpace(Method)
                || !string.IsNullOrWhiteSpace(Path)
                || Body is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined })
            {
                yield return new ValidationResult(
                    "Transaction entries cannot specify method, path, or body.",
                    [nameof(Kind)]);
            }

            yield break;
        }

        if (Operations is { Count: > 0 })
        {
            yield return new ValidationResult(
                "Request entries cannot specify operations. Set kind to 'transaction' for a transaction group.",
                [nameof(Operations)]);
        }

        if (string.IsNullOrWhiteSpace(Method) || !AllowedMethods.Contains(Method))
        {
            yield return new ValidationResult(
                $"Unsupported HTTP method '{Method}'. Allowed methods: GET, POST, PUT, PATCH, DELETE.",
                [nameof(Method)]);
        }

        if (string.IsNullOrWhiteSpace(Path)
            || !Path.StartsWith('/')
            || Path.StartsWith("//", StringComparison.Ordinal))
        {
            yield return new ValidationResult(
                "Operation path must be a relative path starting with '/'.",
                [nameof(Path)]);
        }
    }
}

/// <summary>
/// Result of a single <see cref="BatchEntry"/> in a <c>POST /api/batch</c> response array.
/// </summary>
public sealed record BatchEntryResult
{
    /// <summary>Caller-assigned identifier, when supplied.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; init; }

    /// <summary>Entry kind: <c>"request"</c> or <c>"transaction"</c>.</summary>
    public required string Kind { get; init; }

    /// <summary>HTTP status code produced by the target endpoint (for request entries).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Status { get; init; }

    /// <summary>Response body parsed as JSON, or <see langword="null"/> when empty (for request entries).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Body { get; init; }

    /// <summary>
    /// Whether this transaction committed (<see langword="true"/>) or rolled back
    /// (<see langword="false"/>) (for transaction entries).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Committed { get; init; }

    /// <summary>Per-child results in execution order (for transaction entries).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BatchEntryResult>? Results { get; init; }
}
