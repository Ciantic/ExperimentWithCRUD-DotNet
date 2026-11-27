using Common.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the shared JSON serializer policy on the host's HTTP pipelines. Service modules
/// and hosts both call this: the policy is idempotent, so composing several modules keeps a
/// single consistent set of serializer rules.
/// </summary>
public static class CommonJsonServiceCollectionExtensions
{
    /// <summary>
    /// Applies <see cref="CommonJsonOptions"/> to MVC controllers and Minimal API endpoints.
    /// Safe to call more than once.
    /// </summary>
    public static IServiceCollection AddCommonJson(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Configure<JsonOptions> instead of AddControllers().AddJsonOptions(...): the policy can
        // be installed without taking ownership of controller registration.
        services.Configure<JsonOptions>(options => CommonJsonOptions.ApplyTo(options.JsonSerializerOptions));
        services.ConfigureHttpJsonOptions(options => CommonJsonOptions.ApplyTo(options.SerializerOptions));

        return services;
    }
}
