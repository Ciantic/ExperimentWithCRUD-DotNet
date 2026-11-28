namespace Common.Batching;

/// <summary>
/// Configuration for the batch execution endpoint.
/// </summary>
public sealed class BatchOptions
{
    /// <summary>Maximum number of operations allowed in a single batch request. Defaults to 100.</summary>
    public int MaxOperations { get; set; } = 100;

    /// <summary>
    /// Path of the batch endpoint itself, used to reject recursive batch calls.
    /// Defaults to <c>/api/batch</c>.
    /// </summary>
    public string BatchPath { get; set; } = "/api/batch";
}
