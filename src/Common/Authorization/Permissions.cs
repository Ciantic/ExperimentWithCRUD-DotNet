namespace Common.Authorization;

/// <summary>
/// Names of global, user-scoped permissions. A permission is carried by a
/// <see cref="ClaimType"/> claim on the user principal. Permissions are
/// deliberately not tenant-scoped: a single user claim applies everywhere.
/// </summary>
public static class Permissions
{
    /// <summary>The claim type that carries a permission value.</summary>
    public const string ClaimType = "permission";

    /// <summary>The action used for patch endpoints.</summary>
    public const string PatchAction = "patch";

    /// <summary>The action used for insert endpoints.</summary>
    public const string InsertAction = "insert";

    /// <summary>The action used for query endpoints.</summary>
    public const string QueryAction = "query";

    /// <summary>Gets the permission for an entity name and action, for example <c>invoice:patch</c>.</summary>
    public static string For(string entity, string action) =>
        Normalize(entity) + ":" + Normalize(action);

    /// <summary>Gets the permission for an entity type and action, for example <c>invoice:patch</c>.</summary>
    public static string For<TEntity>(string action) =>
        For(typeof(TEntity).Name, action);

    /// <summary>Gets the patch permission for an entity name.</summary>
    public static string Patch(string entity) => For(entity, PatchAction);

    /// <summary>Gets the insert permission for an entity name.</summary>
    public static string Insert(string entity) => For(entity, InsertAction);

    /// <summary>Gets the query permission for an entity name.</summary>
    public static string Query(string entity) => For(entity, QueryAction);

    /// <summary>Gets the patch permission for an entity type.</summary>
    public static string Patch<TEntity>() => For<TEntity>(PatchAction);

    /// <summary>Gets the insert permission for an entity type.</summary>
    public static string Insert<TEntity>() => For<TEntity>(InsertAction);

    /// <summary>Gets the query permission for an entity type.</summary>
    public static string Query<TEntity>() => For<TEntity>(QueryAction);

    /// <summary>Normalizes an entity name or action to the form used in permission claims.</summary>
    public static string Normalize(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value.ToLowerInvariant();
    }

    /// <summary>Returns whether a policy name follows the permission convention, such as <c>invoice:patch</c>.</summary>
    public static bool IsPermissionName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var separator = value.IndexOf(':');
        return separator > 0 && separator < value.Length - 1;
    }
}
