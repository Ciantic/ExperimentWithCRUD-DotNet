using Common.Persistence;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers <see cref="SchemaCreationService"/> and the schema scripts that
/// services contribute to it.
/// </summary>
public static class SchemaCreationServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SchemaCreationService"/> as a singleton and returns a
    /// builder for contributing <see cref="ISchemaScript"/> snippets. Services
    /// also call this, so it is safe to call more than once.
    /// </summary>
    public static SchemaCreationBuilder AddSchemaCreation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<SchemaCreationService>();

        return new SchemaCreationBuilder(services);
    }
}
