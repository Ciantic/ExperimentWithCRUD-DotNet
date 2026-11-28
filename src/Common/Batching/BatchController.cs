using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Common.Batching;

/// <summary>
/// Executes a batch of API operations and (optionally nested) transaction blocks sequentially.
/// </summary>
[ApiController]
[Authorize]
[Route("api/batch")]
public sealed class BatchController(
    BatchExecutor executor,
    IOptions<BatchOptions> options) : ControllerBase
{
    private readonly BatchExecutor _executor = executor;
    private readonly BatchOptions _options = options.Value;

    /// <summary>Executes the requested batch entries.</summary>
    [HttpPost]
    [ProducesResponseType<IReadOnlyList<BatchEntryResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExecuteAsync(
        [FromBody] IReadOnlyList<BatchEntry> entries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (HttpContext.Items.ContainsKey(BatchExecutor.SubRequestItemKey))
        {
            ModelState.AddModelError(string.Empty, "Nested batch requests are not allowed.");
            return ValidationProblem(ModelState);
        }

        if (entries.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "At least one batch entry is required.");
            return ValidationProblem(ModelState);
        }

        var leafCount = 0;
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        ValidateEntries(entries, prefix: string.Empty, transactionDepth: 0, seenIds, ref leafCount);

        if (leafCount > _options.MaxOperations)
        {
            ModelState.AddModelError(
                string.Empty,
                $"A batch may contain at most {_options.MaxOperations} operations.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var results = await _executor.ExecuteAsync(HttpContext, entries, cancellationToken);
        return Ok(results);
    }

    private void ValidateEntries(
        IReadOnlyList<BatchEntry> entries,
        string prefix,
        int transactionDepth,
        HashSet<string> seenIds,
        ref int leafCount)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var entryKey = string.IsNullOrEmpty(prefix) ? $"[{i}]" : $"{prefix}[{i}]";

            if (!string.IsNullOrWhiteSpace(entry.Id) && !seenIds.Add(entry.Id))
            {
                ModelState.AddModelError(
                    $"{entryKey}.{nameof(BatchEntry.Id)}",
                    $"Duplicate entry id '{entry.Id}'.");
            }

            if (entry.IsTransaction)
            {
                var nextDepth = transactionDepth + 1;
                if (nextDepth > _options.MaxTransactionDepth)
                {
                    ModelState.AddModelError(
                        entryKey,
                        $"Transaction nesting depth exceeds the maximum of {_options.MaxTransactionDepth}.");
                    continue;
                }

                if (entry.Operations is not null)
                {
                    ValidateEntries(
                        entry.Operations,
                        $"{entryKey}.{nameof(BatchEntry.Operations)}",
                        nextDepth,
                        seenIds,
                        ref leafCount);
                }
            }
            else
            {
                leafCount++;

                if (entry.Path is not null && _executor.IsBatchPath(entry.Path))
                {
                    ModelState.AddModelError(
                        $"{entryKey}.{nameof(BatchEntry.Path)}",
                        "Recursive calls to the batch endpoint are not allowed.");
                }
            }
        }
    }
}
