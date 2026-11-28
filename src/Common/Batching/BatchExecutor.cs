using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Json;

namespace Common.Batching;

/// <summary>
/// Executes <see cref="BatchRequest"/> sub-requests in-process through the captured
/// ASP.NET Core pipeline, optionally wrapping all operations in a single database transaction.
/// </summary>
public sealed class BatchExecutor(
    BatchPipeline pipeline,
    IServiceScopeFactory scopeFactory,
    IOptions<BatchOptions> options)
{
    internal const string SubRequestItemKey = "Common.Batching.IsSubRequest";

    private readonly BatchPipeline _pipeline = pipeline;
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly BatchOptions _options = options.Value;

    /// <summary>
    /// Executes the operations in <paramref name="request"/> sequentially.
    /// </summary>
    public async Task<BatchResponse> ExecuteAsync(
        HttpContext outerContext,
        BatchRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outerContext);
        ArgumentNullException.ThrowIfNull(request);

        if (outerContext.Items.ContainsKey(SubRequestItemKey))
        {
            throw new InvalidOperationException("Nested batch requests are not allowed.");
        }

        if (request.Transactional)
        {
            return await ExecuteTransactionalAsync(outerContext, request, cancellationToken);
        }

        return await ExecuteNonTransactionalAsync(outerContext, request, cancellationToken);
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="path"/> targets the batch endpoint itself.
    /// </summary>
    public bool IsBatchPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var pathOnly = SplitPathAndQuery(path).Path;
        var normalizedTarget = TrimTrailingSlash(pathOnly);
        var normalizedBatch = TrimTrailingSlash(_options.BatchPath);

        return normalizedTarget.Equals(normalizedBatch, StringComparison.OrdinalIgnoreCase)
            || normalizedTarget.StartsWith(normalizedBatch + "/", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<BatchResponse> ExecuteTransactionalAsync(
        HttpContext outerContext,
        BatchRequest request,
        CancellationToken cancellationToken)
    {
        var db = outerContext.RequestServices.GetRequiredService<IBatchDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var results = new List<BatchOperationResult>(request.Operations.Count);
        var failed = false;

        foreach (var operation in request.Operations)
        {
            db.ChangeTracker.Clear();

            var result = await ExecuteOperationAsync(
                outerContext,
                outerContext.RequestServices,
                operation,
                cancellationToken);

            results.Add(result);

            if (result.Status >= StatusCodes.Status400BadRequest)
            {
                failed = true;
                break;
            }
        }

        db.ChangeTracker.Clear();

        if (failed)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new BatchResponse
            {
                Transactional = true,
                Committed = false,
                Results = results,
            };
        }

        await transaction.CommitAsync(cancellationToken);
        return new BatchResponse
        {
            Transactional = true,
            Committed = true,
            Results = results,
        };
    }

    private async Task<BatchResponse> ExecuteNonTransactionalAsync(
        HttpContext outerContext,
        BatchRequest request,
        CancellationToken cancellationToken)
    {
        var results = new List<BatchOperationResult>(request.Operations.Count);

        foreach (var operation in request.Operations)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var result = await ExecuteOperationAsync(
                outerContext,
                scope.ServiceProvider,
                operation,
                cancellationToken);

            results.Add(result);
        }

        return new BatchResponse
        {
            Transactional = false,
            Committed = true,
            Results = results,
        };
    }

    private async Task<BatchOperationResult> ExecuteOperationAsync(
        HttpContext outerContext,
        IServiceProvider serviceProvider,
        BatchOperation operation,
        CancellationToken cancellationToken)
    {
        var (path, query) = SplitPathAndQuery(operation.Path);

        using var requestStream = CreateRequestBodyStream(operation.Body, out var hasBody);
        using var responseStream = new MemoryStream();

        var subContext = new DefaultHttpContext
        {
            RequestServices = serviceProvider,
            User = outerContext.User,
            TraceIdentifier = outerContext.TraceIdentifier,
            RequestAborted = cancellationToken,
        };

        subContext.Items[SubRequestItemKey] = true;

        subContext.Request.Method = operation.Method.ToUpperInvariant();
        subContext.Request.Scheme = outerContext.Request.Scheme;
        subContext.Request.Host = outerContext.Request.Host;
        subContext.Request.Protocol = outerContext.Request.Protocol;
        subContext.Request.Path = new PathString(path);
        subContext.Request.QueryString = query;
        subContext.Request.Headers.Accept = "application/json";

        subContext.Features.Set<IHttpRequestBodyDetectionFeature>(new BatchRequestBodyDetectionFeature(hasBody));

        if (hasBody)
        {
            subContext.Request.ContentType = "application/json; charset=utf-8";
            subContext.Request.ContentLength = requestStream.Length;
            subContext.Request.Body = requestStream;
        }
        else
        {
            subContext.Request.Body = Stream.Null;
        }

        subContext.Response.Body = responseStream;

        await _pipeline.Next(subContext);

        var body = await ReadResponseBodyAsync(responseStream, subContext.Response.ContentType, cancellationToken);

        return new BatchOperationResult
        {
            Id = operation.Id,
            Status = subContext.Response.StatusCode,
            Body = body,
        };
    }

    private static MemoryStream CreateRequestBodyStream(JsonElement? body, out bool hasBody)
    {
        if (body is not { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } element)
        {
            hasBody = false;
            return new MemoryStream();
        }

        hasBody = true;
        var bytes = Encoding.UTF8.GetBytes(element.GetRawText());
        return new MemoryStream(bytes, writable: false);
    }

    private static async Task<JsonElement?> ReadResponseBodyAsync(
        MemoryStream responseStream,
        string? contentType,
        CancellationToken cancellationToken)
    {
        if (responseStream.Length == 0)
        {
            return null;
        }

        responseStream.Position = 0;

        if (contentType is not null && contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var document = await JsonDocument.ParseAsync(responseStream, cancellationToken: cancellationToken);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                responseStream.Position = 0;
            }
        }

        using var reader = new StreamReader(responseStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        return JsonSerializer.SerializeToElement(text);
    }

    private static (string Path, QueryString Query) SplitPathAndQuery(string rawPath)
    {
        var queryIndex = rawPath.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex < 0)
        {
            return (rawPath, QueryString.Empty);
        }

        return (rawPath[..queryIndex], new QueryString(rawPath[queryIndex..]));
    }

    private static string TrimTrailingSlash(string value)
    {
        var trimmed = value.TrimEnd('/');
        return trimmed.Length == 0 ? "/" : trimmed;
    }

    private sealed class BatchRequestBodyDetectionFeature(bool canHaveBody) : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody { get; } = canHaveBody;
    }
}
