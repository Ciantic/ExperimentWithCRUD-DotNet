using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Common.Batching;

/// <summary>
/// Request payload for <c>POST /api/batch</c>.
/// </summary>
public sealed record BatchRequest : IValidatableObject
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "POST",
        "PUT",
        "PATCH",
        "DELETE",
    };

    /// <summary>
    /// When <see langword="true"/>, all operations execute sequentially inside a single
    /// database transaction that rolls back if any operation returns HTTP 400 or higher.
    /// </summary>
    public bool Transactional { get; init; }

    /// <summary>Ordered list of HTTP operations to execute.</summary>
    public required IReadOnlyList<BatchOperation> Operations { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Operations.Count == 0)
        {
            yield return new ValidationResult(
                "At least one operation is required.",
                [nameof(Operations)]);
            yield break;
        }

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < Operations.Count; i++)
        {
            var operation = Operations[i];
            var prefix = $"{nameof(Operations)}[{i}]";

            if (!string.IsNullOrWhiteSpace(operation.Id) && !seenIds.Add(operation.Id))
            {
                yield return new ValidationResult(
                    $"Duplicate operation id '{operation.Id}'.",
                    [$"{prefix}.{nameof(BatchOperation.Id)}"]);
            }

            if (string.IsNullOrWhiteSpace(operation.Method) || !AllowedMethods.Contains(operation.Method))
            {
                yield return new ValidationResult(
                    $"Unsupported HTTP method '{operation.Method}'. Allowed methods: GET, POST, PUT, PATCH, DELETE.",
                    [$"{prefix}.{nameof(BatchOperation.Method)}"]);
            }

            if (string.IsNullOrWhiteSpace(operation.Path)
                || !operation.Path.StartsWith('/')
                || operation.Path.StartsWith("//", StringComparison.Ordinal))
            {
                yield return new ValidationResult(
                    "Operation path must be a relative path starting with '/'.",
                    [$"{prefix}.{nameof(BatchOperation.Path)}"]);
            }
        }
    }
}

/// <summary>
/// A single sub-request inside a <see cref="BatchRequest"/>.
/// </summary>
public sealed record BatchOperation
{
    /// <summary>Optional caller-assigned identifier echoed back in the corresponding result.</summary>
    public string? Id { get; init; }

    /// <summary>HTTP method (GET, POST, PUT, PATCH, DELETE).</summary>
    public required string Method { get; init; }

    /// <summary>Relative request path, optionally including a query string (for example <c>/api/invoices?limit=10</c>).</summary>
    public required string Path { get; init; }

    /// <summary>Optional JSON request body.</summary>
    public JsonElement? Body { get; init; }
}

/// <summary>
/// Response payload returned by <c>POST /api/batch</c>.
/// </summary>
public sealed record BatchResponse
{
    /// <summary>Whether the batch was executed inside a database transaction.</summary>
    public required bool Transactional { get; init; }

    /// <summary>
    /// <see langword="true"/> when the batch completed normally (or ran non-transactionally);
    /// <see langword="false"/> when a transactional batch rolled back after a failing operation.
    /// </summary>
    public required bool Committed { get; init; }

    /// <summary>Per-operation results in execution order.</summary>
    public required IReadOnlyList<BatchOperationResult> Results { get; init; }
}

/// <summary>
/// Result of a single sub-request inside a <see cref="BatchResponse"/>.
/// </summary>
public sealed record BatchOperationResult
{
    /// <summary>Caller-assigned operation identifier, when supplied.</summary>
    public string? Id { get; init; }

    /// <summary>HTTP status code produced by the target endpoint.</summary>
    public required int Status { get; init; }

    /// <summary>Response body parsed as JSON, or <see langword="null"/> when the response had no content.</summary>
    public JsonElement? Body { get; init; }
}
