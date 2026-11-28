using Microsoft.AspNetCore.Http;

namespace Common.Batching;

/// <summary>
/// Holds the post-authentication <see cref="RequestDelegate"/> captured by
/// <c>app.UseBatching()</c> so batch sub-requests can re-enter routing,
/// authorization, and endpoint execution without re-running authentication.
/// </summary>
public sealed class BatchPipeline
{
    private RequestDelegate? _next;

    /// <summary>Gets the captured downstream request delegate.</summary>
    public RequestDelegate Next =>
        _next ?? throw new InvalidOperationException(
            "The batch pipeline has not been initialized. Call app.UseBatching() after app.UseAuthentication() and before app.UseRouting().");

    internal void SetNext(RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(next);
        _next = next;
    }
}
