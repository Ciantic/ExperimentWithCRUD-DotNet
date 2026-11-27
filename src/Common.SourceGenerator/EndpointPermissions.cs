namespace Common.SourceGenerator;

/// <summary>
/// Mirrors <c>Common.Authorization.Permissions</c> so generated policy names
/// match the permissions the host puts on user claims.
/// </summary>
internal static class EndpointPermissions
{
    public const string PatchAction = "patch";
    public const string InsertAction = "insert";

    public static string For(string entityName, string action) =>
        entityName.ToLowerInvariant() + ":" + action;
}
