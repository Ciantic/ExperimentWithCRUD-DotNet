namespace Common.Persistence;

/// <summary>
/// A SQL snippet that must run after the EF Core model has created the schema.
/// Used for database objects EF Core cannot model, such as trigger functions and
/// triggers.
/// </summary>
public interface ISchemaScript
{
    /// <summary>
    /// Gets the relative execution order. Lower values run first; scripts with
    /// the same order run in the order they were registered.
    /// </summary>
    int Order => 0;

    /// <summary>Gets the SQL to execute.</summary>
    string Sql { get; }
}
