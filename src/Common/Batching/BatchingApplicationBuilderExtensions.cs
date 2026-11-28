using Common.Batching;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Wires the post-authentication middleware pipeline used by <see cref="BatchExecutor"/>.
/// </summary>
public static class BatchingApplicationBuilderExtensions
{
    /// <summary>
    /// Captures the downstream pipeline so batch sub-requests re-enter routing,
    /// authorization, and endpoint execution without re-running authentication.
    /// Call after <c>app.UseAuthentication()</c> and before <c>app.UseRouting()</c>.
    /// </summary>
    public static IApplicationBuilder UseBatching(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var pipeline = app.ApplicationServices.GetRequiredService<BatchPipeline>();
        return app.Use(next =>
        {
            pipeline.SetNext(next);
            return next;
        });
    }
}
