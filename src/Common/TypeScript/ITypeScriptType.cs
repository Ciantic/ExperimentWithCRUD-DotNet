namespace Common.TypeScript;

/// <summary>
/// Describes how a .NET type maps to an explicit TypeScript type and a Zod v4 schema.
/// </summary>
public sealed record TypeScriptTypeDefinition
{
    /// <summary>Exported TypeScript symbol name (for example, <c>Money</c>).</summary>
    public required string Name { get; init; }

    /// <summary>TypeScript type expression (for example, <c>string &amp; Brand&lt;"Money"&gt;</c>).</summary>
    public required string TypeScriptType { get; init; }

    /// <summary>Zod v4 schema expression (for example, <c>z.string().brand&lt;"Money"&gt;()</c>).</summary>
    public required string ZodSchema { get; init; }

    /// <summary>Optional JSDoc description emitted above the exported type and schema.</summary>
    public string? Description { get; init; }

    /// <summary>Whether the definition references <c>Brand&lt;...&gt;</c> from <c>primitives/Brand</c>.</summary>
    public bool UsesBrand { get; init; }
}

/// <summary>
/// Implemented by value types or generated contracts that define a bespoke
/// TypeScript type and Zod v4 schema representation.
/// </summary>
public interface ITypeScriptType
{
    static abstract TypeScriptTypeDefinition TypeScriptDefinition { get; }
}
