using Microsoft.Extensions.DependencyInjection;

namespace Common.Persistence;

/// <summary>
/// Adds <see cref="ISchemaScript"/> snippets to the service collection.
/// Obtained from <c>AddSchemaCreation</c>; every service contributes its own
/// scripts, and <see cref="SchemaCreationService"/> runs them all.
/// </summary>
/// <remarks>
/// The builder mutates the service collection rather than the resolved service,
/// because registrations happen before the service provider is built. This is
/// the same pattern as <c>AddControllers()</c> and <c>AddHealthChecks()</c>.
/// </remarks>
public sealed class SchemaCreationBuilder
{
    internal SchemaCreationBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>Gets the service collection the scripts are registered in.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Adds a SQL snippet to run after the schema is created.</summary>
    /// <param name="sql">
    /// The SQL to execute. It must be idempotent (<c>create or replace</c>) because
    /// it runs every time the schema is ensured.
    /// </param>
    /// <param name="order">Relative execution order; lower runs first.</param>
    public SchemaCreationBuilder AddScript(string sql, int order = 0) =>
        AddScript(new SqlSchemaScript(sql, order));

    /// <summary>Adds a custom schema script implementation.</summary>
    public SchemaCreationBuilder AddScript(ISchemaScript script)
    {
        ArgumentNullException.ThrowIfNull(script);

        Services.AddSingleton(script);

        return this;
    }
}
