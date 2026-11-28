namespace Common.Batching;

/// <summary>
/// Configuration for the batch execution endpoint.
/// </summary>
public sealed class BatchOptions
{
    /// <summary>Maximum number of HTTP request operations allowed across a single batch. Defaults to 100.</summary>
    public int MaxOperations { get; set; } = 100;

    /// <summary>Maximum nesting depth of transaction blocks. Defaults to 8.</summary>
    public int MaxTransactionDepth { get; set; } = 8;

    /// <summary>
    /// Path of the batch endpoint itself, used to reject recursive batch calls.
    /// Defaults to <c>/api/batch</c>.
    /// </summary>
    public string BatchPath { get; set; } = "/api/batch";
}
