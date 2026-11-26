using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Text;

namespace Common.Persistence;

/// <summary>
/// Creates the database schema from the EF Core model and runs the
/// <see cref="ISchemaScript"/> snippets that the model cannot express.
/// </summary>
/// <remarks>
/// Services contribute snippets through <c>AddSchemaCreation().AddScript(...)</c>,
/// so the host does not need to know which SQL a service requires. Snippets run
/// after <c>EnsureCreated</c> has created the tables, ordered by
/// <see cref="ISchemaScript.Order"/> and then by registration order.
/// </remarks>
public sealed class SchemaCreationService
{
    private readonly ISchemaScript[] _scripts;

    public SchemaCreationService(IEnumerable<ISchemaScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);

        // OrderBy is a stable sort, so equal orders keep registration order.
        _scripts = [.. scripts.OrderBy(script => script.Order)];

        if (_scripts.Any(script => string.IsNullOrWhiteSpace(script.Sql)))
        {
            throw new ArgumentException("Schema scripts must have a non-empty SQL body.", nameof(scripts));
        }
    }

    /// <summary>Gets the scripts executed after the schema has been created, in execution order.</summary>
    public IReadOnlyList<ISchemaScript> Scripts => _scripts;

    /// <summary>
    /// Ensures the database schema exists, then runs the registered scripts.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> if the database or its tables were created;
    /// otherwise <see langword="false" />.
    /// </returns>
    public async Task<bool> EnsureCreatedAsync(
        DatabaseFacade database,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        // The scripts must be create-or-replace so they can repair an existing
        // schema, and they run on every call because EnsureCreated may no-op.
        var created = await database.EnsureCreatedAsync(cancellationToken);
        await ExecuteScriptsAsync(database, cancellationToken);

        return created;
    }

    /// <summary>Runs the registered scripts in execution order.</summary>
    public async Task ExecuteScriptsAsync(
        DatabaseFacade database,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);

        foreach (var script in _scripts)
        {
            await database.ExecuteSqlRawAsync(script.Sql, cancellationToken);
        }
    }

    /// <summary>
    /// Generates the DDL for the model, followed by the registered scripts.
    /// </summary>
    public string GenerateCreateScript(DatabaseFacade database)
    {
        ArgumentNullException.ThrowIfNull(database);

        var builder = new StringBuilder(database.GenerateCreateScript());
        foreach (var script in _scripts)
        {
            builder.AppendLine().AppendLine(script.Sql);
        }

        return builder.ToString();
    }
}
