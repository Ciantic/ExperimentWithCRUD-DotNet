using Common.Batching;
using Common.Serialization;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the in-process batch execution endpoint and its <see cref="IBatchDbContext"/> binding.
/// </summary>
public static class BatchingServiceCollectionExtensions
{
    /// <summary>
    /// Adds the batch execution services and <see cref="BatchController"/> backed by
    /// <typeparamref name="TContext"/> for transactional batches.
    /// Pair with <c>app.UseBatching()</c> after <c>app.UseAuthentication()</c> and before <c>app.UseRouting()</c>.
    /// </summary>
    public static IServiceCollection AddBatchTransactions<TContext>(
        this IServiceCollection services,
        Action<BatchOptions>? configure = null)
        where TContext : DbContext, IBatchDbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IBatchDbContext>(sp => sp.GetRequiredService<TContext>());
        services.TryAddSingleton<BatchPipeline>();
        services.TryAddSingleton<BatchExecutor>();

        var optionsBuilder = services.AddOptions<BatchOptions>();
        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        services.AddCommonJson();

        services
            .AddMvcCore()
            .ConfigureApplicationPartManager(parts =>
            {
                var commonAssembly = typeof(BatchController).Assembly;
                if (!parts.ApplicationParts.OfType<AssemblyPart>().Any(part => part.Assembly == commonAssembly))
                {
                    parts.ApplicationParts.Add(new AssemblyPart(commonAssembly));
                }
            });

        return services;
    }
}
