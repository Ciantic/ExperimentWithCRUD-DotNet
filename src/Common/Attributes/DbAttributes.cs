namespace Common.Attributes;

/// <summary>Generates a <c>{Entity}Patch</c> contract for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class DbPatchableAttribute : Attribute
{
}

/// <summary>Generates a <c>{Entity}Insert</c> contract for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class DbInsertableAttribute : Attribute
{
}

/// <summary>Generates query contracts (<c>{Entity}Query</c>, <c>{Entity}Filter</c>, <c>{Entity}Projection</c>) for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class DbQueryableAttribute : Attribute
{
}

/// <summary>Marks a property as allowed in <c>orderBy</c> clauses on a queryable entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbOrderAttribute : Attribute
{
}

/// <summary>Marks a navigation property as opt-in for <c>include</c> on a queryable entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbIncludeAttribute : Attribute
{
}

/// <summary>Marks the optimistic concurrency version of an entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbVersionAttribute : Attribute
{
}

/// <summary>Marks the tenant discriminator of an entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbTenantAttribute : Attribute
{
}

/// <summary>Marks the creation timestamp of an entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbCreatedAtAttribute : Attribute
{
}

/// <summary>Marks the last-update timestamp of an entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbUpdatedAtAttribute : Attribute
{
}

/// <summary>Marks the soft-delete timestamp of an entity.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbDeletedAtAttribute : Attribute
{
}

/// <summary>Filter operators allowed on a queryable entity property.</summary>
public enum Op
{
    /// <summary>Equal to a single value (<c>=</c>).</summary>
    Eq,

    /// <summary>Not equal to a single value (<c>!=</c>).</summary>
    Neq,

    /// <summary>Matches any value in an array (<c>= ANY</c> / <c>IN</c>).</summary>
    Any,

    /// <summary>Matches no value in an array (<c>!= ALL</c> / <c>NOT IN</c>).</summary>
    NotAny,

    /// <summary>Greater than a single value (<c>&gt;</c>).</summary>
    Gt,

    /// <summary>Greater than or equal to a single value (<c>&gt;=</c>).</summary>
    Gte,

    /// <summary>Less than a single value (<c>&lt;</c>).</summary>
    Lt,

    /// <summary>Less than or equal to a single value (<c>&lt;=</c>).</summary>
    Lte,

    /// <summary>Inclusive range between two values (<c>&gt;= min AND &lt;= max</c>).</summary>
    Between,

    /// <summary>Contains a substring.</summary>
    Contains,

    /// <summary>Starts with a prefix.</summary>
    StartsWith,

    /// <summary>Ends with a suffix.</summary>
    EndsWith,

    /// <summary>Matches a SQL <c>LIKE</c> pattern.</summary>
    Like,

    /// <summary>Matches a case-insensitive PostgreSQL <c>ILIKE</c> pattern.</summary>
    ILike,

    /// <summary>Checks whether the value is null or non-null (<c>IS [NOT] NULL</c>).</summary>
    IsNull,
}

/// <summary>Declares the query filter operators allowed for the annotated property.</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false, AllowMultiple = false)]
public sealed class DbQueryOpsAttribute(params Op[] ops) : Attribute
{
    public IReadOnlyList<Op> Ops { get; } = ops;
}

/// <summary>Generates a PATCH controller for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class PatchableEndpointAttribute(Type dbContextType, string route) : Attribute
{
    public Type DbContextType { get; } = dbContextType;

    public string Route { get; } = route;

    public string? ControllerName { get; set; }

    public string? Namespace { get; set; }

    public string? OperationId { get; set; }
}

/// <summary>Generates a POST controller for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class InsertableEndpointAttribute(Type dbContextType, string route) : Attribute
{
    public Type DbContextType { get; } = dbContextType;

    public string Route { get; } = route;

    public string? ControllerName { get; set; }

    public string? Namespace { get; set; }

    public string? OperationId { get; set; }
}

/// <summary>Generates a GET query controller for the annotated entity.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class QueryableEndpointAttribute(Type dbContextType, string route) : Attribute
{
    public Type DbContextType { get; } = dbContextType;

    public string Route { get; } = route;

    public string? ControllerName { get; set; }

    public string? Namespace { get; set; }

    public string? OperationId { get; set; }

    public int DefaultLimit { get; set; } = Common.Query.QueryDefaults.DefaultLimit;

    public int MaxLimit { get; set; } = Common.Query.QueryDefaults.MaxLimit;
}
