namespace Common.Persistence;

/// <summary>Schema script with a literal SQL body.</summary>
public sealed class SqlSchemaScript : ISchemaScript
{
    public SqlSchemaScript(string sql, int order = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);

        Sql = sql;
        Order = order;
    }

    public int Order { get; }

    public string Sql { get; }
}
