using System.Diagnostics.CodeAnalysis;

namespace Common.Query;

/// <summary>Default limits and safety bounds for query endpoints.</summary>
public static class QueryDefaults
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;
    public const int MaxFilterDepth = 16;
    public const int MaxFilterNodes = 128;
    public const int MaxIncludeDepth = 3;
}

/// <summary>Sort direction for an <c>orderBy</c> clause.</summary>
public enum OrderDirection
{
    Asc,
    Desc,
}

/// <summary>Logical conjunction of filter clauses.</summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "C#-only query AST type matching the filter DSL.")]
public sealed record And<TFilter>(IReadOnlyList<TFilter> Clauses);

/// <summary>Logical disjunction of filter clauses.</summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "C#-only query AST type matching the filter DSL.")]
public sealed record Or<TFilter>(IReadOnlyList<TFilter> Clauses);

/// <summary>Equal to a single value (<c>=</c>).</summary>
public sealed record Eq<T>(T Value);

/// <summary>Not equal to a single value (<c>!=</c>).</summary>
public sealed record Neq<T>(T Value);

/// <summary>Matches any value in a list (<c>= ANY</c> / <c>IN</c>).</summary>
public sealed record Any<T>(IReadOnlyList<T> Values);

/// <summary>Matches no value in a list (<c>!= ALL</c> / <c>NOT IN</c>).</summary>
public sealed record NotAny<T>(IReadOnlyList<T> Values);

/// <summary>Greater than a single value (<c>&gt;</c>).</summary>
public sealed record Gt<T>(T Value);

/// <summary>Greater than or equal to a single value (<c>&gt;=</c>).</summary>
public sealed record Gte<T>(T Value);

/// <summary>Less than a single value (<c>&lt;</c>).</summary>
public sealed record Lt<T>(T Value);

/// <summary>Less than or equal to a single value (<c>&lt;=</c>).</summary>
public sealed record Lte<T>(T Value);

/// <summary>Inclusive range between <see cref="Min"/> and <see cref="Max"/>.</summary>
public sealed record Between<T>(T Min, T Max);

/// <summary>Contains a substring.</summary>
public sealed record Contains(string Value);

/// <summary>Collection contains an element (<c>value = ANY(column)</c>).</summary>
public sealed record Contains<T>(T Value);

/// <summary>Starts with a prefix.</summary>
public sealed record StartsWith(string Value);

/// <summary>Ends with a suffix.</summary>
public sealed record EndsWith(string Value);

/// <summary>Matches a SQL <c>LIKE</c> pattern.</summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "C#-only query AST type matching the filter DSL.")]
public sealed record Like(string Value);

/// <summary>Matches a case-insensitive PostgreSQL <c>ILIKE</c> pattern.</summary>
public sealed record ILike(string Value);

/// <summary>Checks whether the column is null (<c>true</c>) or non-null (<c>false</c>).</summary>
public sealed record IsNull(bool Value);

/// <summary>
/// Implemented by generated query contracts for tenant-scoped entities so
/// <see cref="Common.Authorization.TenantPermissionAttribute"/> can read the
/// top-level <c>tenantId</c> filter without coupling to generated types.
/// </summary>
public interface IQueryTenantProvider
{
    /// <summary>
    /// Returns the tenant ids constrained at the top level (AND-level) of the
    /// query's filters. An empty list means no top-level tenant constraint was
    /// supplied, which causes <see cref="Common.Authorization.TenantPermissionAttribute"/>
    /// to forbid callers without a global permission.
    /// </summary>
    IReadOnlyList<object> GetTopLevelTenantIds();
}

/// <summary>
/// Implemented by generated query contracts so
/// <see cref="Common.Authorization.TenantPermissionAttribute"/> can require
/// query permissions for every entity traversed via <c>include</c>.
/// </summary>
public interface IQueryPermissionProvider
{
    /// <summary>Adds the permissions required by any active <c>include</c> branches.</summary>
    void CollectIncludedPermissions(ISet<string> permissions);
}
