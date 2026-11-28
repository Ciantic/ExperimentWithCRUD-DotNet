using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Common.Batching;

/// <summary>
/// Executes a batch of API operations sequentially, optionally inside a single database transaction.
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

    /// <summary>Executes the requested batch of operations.</summary>
    [HttpPost]
    [ProducesResponseType<BatchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExecuteAsync(
        [FromBody] BatchRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (HttpContext.Items.ContainsKey(BatchExecutor.SubRequestItemKey))
        {
            ModelState.AddModelError(string.Empty, "Nested batch requests are not allowed.");
            return ValidationProblem(ModelState);
        }

        if (request.Operations.Count > _options.MaxOperations)
        {
            ModelState.AddModelError(
                nameof(BatchRequest.Operations),
                $"A batch may contain at most {_options.MaxOperations} operations.");
            return ValidationProblem(ModelState);
        }

        for (var i = 0; i < request.Operations.Count; i++)
        {
            if (_executor.IsBatchPath(request.Operations[i].Path))
            {
                ModelState.AddModelError(
                    $"{nameof(BatchRequest.Operations)}[{i}].{nameof(BatchOperation.Path)}",
                    "Recursive calls to the batch endpoint are not allowed.");
            }
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var response = await _executor.ExecuteAsync(HttpContext, request, cancellationToken);
        return Ok(response);
    }
}
