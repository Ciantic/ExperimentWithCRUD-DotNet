using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Common.SourceGenerator;

/// <summary>
/// Generates a POST controller for an entity marked with
/// <c>Common.Attributes.InsertableEndpointAttribute</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class InsertEndpointGenerator : IIncrementalGenerator
{
    private const string InsertableEndpointAttributeName = "Common.Attributes.InsertableEndpointAttribute";
    private const string InsertableAttributeName = "Common.Attributes.DbInsertableAttribute";
    private const string DbVersionAttributeName = DbContractGenerator.DbVersionAttributeName;
    private const string DbTenantAttributeName = DbContractGenerator.DbTenantAttributeName;
    private const string DbCreatedAtAttributeName = DbContractGenerator.DbCreatedAtAttributeName;
    private const string DbUpdatedAtAttributeName = DbContractGenerator.DbUpdatedAtAttributeName;
    private const string DbDeletedAtAttributeName = "Common.Attributes.DbDeletedAtAttribute";

    private static readonly DiagnosticDescriptor NotInsertable = new(
        id: "DBI001",
        title: "Insert endpoint requires an insertable entity",
        messageFormat: "Type '{0}' must be marked with [DbInsertable] to generate an insert endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingDbContext = new(
        id: "DBI002",
        title: "Insert endpoint requires a DbContext",
        messageFormat: "Type '{0}' must specify a DbContext type in [InsertableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingRoute = new(
        id: "DBI003",
        title: "Insert endpoint requires a route",
        messageFormat: "Type '{0}' must specify a non-empty route in [InsertableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidKey = new(
        id: "DBI004",
        title: "Insert endpoint requires a single key",
        messageFormat: "Type '{0}' must have exactly one key property to generate an insert endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingTenant = new(
        id: "DBI005",
        title: "Insert endpoint requires a tenant",
        messageFormat: "Type '{0}' must have a property marked with [DbTenant] to generate an insert endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor GenericEntity = new(
        id: "DBI006",
        title: "Insert endpoint does not support generic entities",
        messageFormat: "Type '{0}' must not be generic to generate an insert endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var endpointModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            InsertableEndpointAttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, _) => BuildModel(
                (INamedTypeSymbol)attributeContext.TargetSymbol,
                attributeContext.Attributes[0]));

        context.RegisterSourceOutput(
            endpointModels,
            static (sourceContext, model) => Emit(sourceContext, model));
    }

    private static EndpointModel? BuildModel(INamedTypeSymbol type, AttributeData attribute)
    {
        if (!type.Locations.Any(location => location.IsInSource))
        {
            return null;
        }

        var controllerName = GetNamedString(attribute, "ControllerName")
            ?? type.Name + "InsertController";
        var hintName = DbContractGenerator.SanitizeHintName(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "_" + controllerName);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var location = type.Locations.FirstOrDefault() ?? Location.None;

        if (type.TypeParameters.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(GenericEntity, location, type.Name));
        }

        if (!type.GetAttributes().Any(current => DbContractGenerator.IsAttribute(current, InsertableAttributeName)))
        {
            diagnostics.Add(Diagnostic.Create(NotInsertable, location, type.Name));
        }

        var dbContextType = attribute.ConstructorArguments.Length > 0
            ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol
            : null;

        if (dbContextType is null)
        {
            diagnostics.Add(Diagnostic.Create(MissingDbContext, location, type.Name));
        }

        var route = attribute.ConstructorArguments.Length > 1
            ? attribute.ConstructorArguments[1].Value as string
            : null;

        if (string.IsNullOrWhiteSpace(route))
        {
            diagnostics.Add(Diagnostic.Create(MissingRoute, location, type.Name));
        }

        var allProperties = DbContractGenerator.GetAllProperties(type).ToArray();
        var keyNames = DbContractGenerator.GetKeyNames(type, allProperties);
        var keyProperty = keyNames.Count == 1
            ? allProperties.FirstOrDefault(property => keyNames.Contains(property.Name))
            : null;

        if (keyProperty is null)
        {
            diagnostics.Add(Diagnostic.Create(InvalidKey, location, type.Name));
        }

        var tenantProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbTenantAttributeName));

        if (tenantProperty is null)
        {
            diagnostics.Add(Diagnostic.Create(MissingTenant, location, type.Name));
        }

        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return new EndpointModel(hintName, Source: null, diagnostics.ToImmutable());
        }

        var versionProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbVersionAttributeName));
        var createdAtProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbCreatedAtAttributeName));
        var updatedAtProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbUpdatedAtAttributeName));
        var deletedAtProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbDeletedAtAttributeName));

        var insertProperties = DbContractGenerator.GetInsertProperties(type).ToArray();

        var source = BuildSource(
            type,
            dbContextType!,
            route!,
            controllerName,
            GetNamedString(attribute, "Namespace") ?? type.ContainingAssembly.Name + ".Controllers",
            GetNamedString(attribute, "OperationId") ?? char.ToLowerInvariant(type.Name[0]) + type.Name.Substring(1) + "Insert",
            keyProperty!,
            tenantProperty!,
            versionProperty,
            createdAtProperty,
            updatedAtProperty,
            deletedAtProperty,
            insertProperties);

        return new EndpointModel(hintName, source, diagnostics.ToImmutable());
    }

    private static string BuildSource(
        INamedTypeSymbol type,
        INamedTypeSymbol dbContextType,
        string route,
        string controllerName,
        string @namespace,
        string operationId,
        IPropertySymbol keyProperty,
        IPropertySymbol tenantProperty,
        IPropertySymbol? versionProperty,
        IPropertySymbol? createdAtProperty,
        IPropertySymbol? updatedAtProperty,
        IPropertySymbol? deletedAtProperty,
        IReadOnlyList<IPropertySymbol> insertProperties)
    {
        var entityType = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var insertType = entityType + "Insert";
        var dbContextTypeName = dbContextType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var keyType = keyProperty.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var keyName = DbContractGenerator.EscapeIdentifier(keyProperty.Name);
        var tenantName = DbContractGenerator.EscapeIdentifier(tenantProperty.Name);
        var versionName = versionProperty is null
            ? null
            : DbContractGenerator.EscapeIdentifier(versionProperty.Name);
        var entityName = type.Name;
        var permission = EndpointPermissions.For(entityName, EndpointPermissions.InsertAction);

        // The insert contract makes a store-generated key optional. Some ID types
        // also expose a New() factory, so use it to create the key client-side.
        var keyIsOptional = DbContractGenerator.IsDatabaseGenerated(
            keyProperty,
            DbContractGenerator.DatabaseGeneratedIdentity);
        var newKeyMethod = keyIsOptional ? FindNewMethod(keyProperty.Type) : null;
        var keyTypeName = keyProperty.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var keyDefault = newKeyMethod is not null
            ? keyTypeName + ".New()"
            : keyTypeName == "global::System.Guid"
                ? "global::System.Guid.NewGuid()"
                : "default!";

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.AppendLine("using System;");
        source.AppendLine("using System.Collections.Generic;");
        source.AppendLine("using System.Linq;");
        source.AppendLine("using System.Threading;");
        source.AppendLine("using System.Threading.Tasks;");
        source.AppendLine("using Common.Authorization;");
        source.AppendLine("using Microsoft.AspNetCore.Authorization;");
        source.AppendLine("using Microsoft.AspNetCore.Http;");
        source.AppendLine("using Microsoft.AspNetCore.Mvc;");
        source.AppendLine("using Microsoft.AspNetCore.Routing;");
        source.AppendLine("using Microsoft.EntityFrameworkCore;");
        source.AppendLine();
        source.Append("namespace ").Append(@namespace).AppendLine(";");
        source.AppendLine();
        source.Append("[ApiController]").AppendLine();
        source.AppendLine("[Authorize]");
        source.Append("[TenantPermission(")
            .Append(SymbolDisplay.FormatLiteral(permission, quote: true))
            .Append(", TenantProperty = ")
            .Append(SymbolDisplay.FormatLiteral(tenantProperty.Name, quote: true))
            .AppendLine(")]");
        source.Append("[Route(").Append(SymbolDisplay.FormatLiteral(route, quote: true)).AppendLine(")]");
        source.Append("public sealed class ").Append(controllerName).Append('(').Append(dbContextTypeName).AppendLine(" dbContext) : ControllerBase");
        source.AppendLine("{");
        source.AppendLine("    [HttpPost]");
        source.Append("    [EndpointName(").Append(SymbolDisplay.FormatLiteral(operationId, quote: true)).AppendLine(")]");
        source.Append("    [ProducesResponseType<").Append(keyType).AppendLine("[]>(StatusCodes.Status201Created)]");
        source.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]");
        source.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]");
        source.AppendLine("    public async Task<IActionResult> InsertAsync(");
        source.Append("        [FromBody] ").Append(insertType).AppendLine("[] inserts,");
        source.AppendLine("        CancellationToken cancellationToken)");
        source.AppendLine("    {");
        source.AppendLine("        if (inserts is null || inserts.Length == 0)");
        source.AppendLine("        {");
        source.AppendLine("            return BadRequest(new ProblemDetails");
        source.AppendLine("            {");
        source.AppendLine("                Title = \"No " + entityName + " records to insert.\",");
        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.Append("        var uniqueKeys = new HashSet<").Append(keyType).AppendLine(">();");
        source.AppendLine();
        source.AppendLine("        foreach (var insert in inserts)");
        source.AppendLine("        {");

        if (keyIsOptional)
        {
            source.Append("            if (insert.").Append(keyName).Append(" is { } key && !uniqueKeys.Add(key))").AppendLine();
        }
        else
        {
            source.Append("            if (!uniqueKeys.Add(insert.").Append(keyName).AppendLine("))");
        }

        source.AppendLine("            {");
        source.AppendLine("                return BadRequest(new ProblemDetails");
        source.AppendLine("                {");
        source.AppendLine("                    Title = \"Duplicate " + entityName + " in insert request.\",");
        source.AppendLine(keyIsOptional
            ? "                    Detail = key.ToString(),"
            : "                    Detail = insert." + keyName + ".ToString(),");
        source.AppendLine("                });");
        source.AppendLine("            }");
        source.AppendLine("        }");
        source.AppendLine();
        source.Append("        var entities = new List<").Append(entityType).AppendLine(">(inserts.Length);");
        source.AppendLine("        var now = global::System.DateTimeOffset.UtcNow;");
        source.AppendLine();
        source.AppendLine("        foreach (var insert in inserts)");
        source.AppendLine("        {");
        source.Append("            entities.Add(new ").Append(entityType).AppendLine();
        source.AppendLine("            {");

        if (versionName is not null)
        {
            source.Append("                ").Append(versionName).AppendLine(" = default,");
        }

        foreach (var property in insertProperties)
        {
            var name = DbContractGenerator.EscapeIdentifier(property.Name);
            string value;

            if (SymbolEqualityComparer.Default.Equals(property, keyProperty))
            {
                value = keyIsOptional
                    ? "insert." + name + " ?? " + keyDefault
                    : "insert." + name;
            }
            else if (SymbolEqualityComparer.Default.Equals(property, createdAtProperty)
                || SymbolEqualityComparer.Default.Equals(property, updatedAtProperty))
            {
                value = RenderTimestampValue(property, "insert." + name);
            }
            else if (SymbolEqualityComparer.Default.Equals(property, deletedAtProperty)
                && !DbContractGenerator.IsNullable(property.Type))
            {
                value = "insert." + name + " ?? default!";
            }
            else
            {
                value = "insert." + name;
            }

            source.Append("                ").Append(name).Append(" = ").Append(value).AppendLine(",");
        }

        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.Append("        dbContext.Set<").Append(entityType).AppendLine(">().AddRange(entities);");
        source.AppendLine();
        source.AppendLine("        try");
        source.AppendLine("        {");
        source.AppendLine("            await dbContext.SaveChangesAsync(cancellationToken);");
        source.AppendLine("        }");
        source.AppendLine("        catch (DbUpdateException)");
        source.AppendLine("        {");
        source.AppendLine("            return Conflict(new ProblemDetails");
        source.AppendLine("            {");
        source.AppendLine("                Title = \"" + entityName + " already exists or violates a unique constraint.\",");
        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.Append("        return Created((string?)null, entities.Select(entity => entity.")
            .Append(keyName)
            .AppendLine(").ToArray());");
        source.AppendLine("    }");
        source.AppendLine("}");

        return source.ToString();
    }

    private static IMethodSymbol? FindNewMethod(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return null;
        }

        return named.GetMembers("New")
            .OfType<IMethodSymbol>()
            .FirstOrDefault(method =>
                method.IsStatic
                && method.DeclaredAccessibility == Accessibility.Public
                && method.Parameters.Length == 0
                && SymbolEqualityComparer.Default.Equals(method.ReturnType, named));
    }

    private static string RenderTimestampValue(IPropertySymbol property, string insertExpression)
    {
        var type = property.Type;

        if (type is INamedTypeSymbol named
            && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
            && named.TypeArguments.Length == 1)
        {
            type = named.TypeArguments[0];
        }

        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) switch
        {
            "global::System.DateTimeOffset" => insertExpression + " ?? global::System.DateTimeOffset.UtcNow",
            "global::System.DateTime" => insertExpression + " ?? global::System.DateTime.UtcNow",
            _ => insertExpression + " ?? default!",
        };
    }

    private static string? GetNamedString(AttributeData attribute, string name)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == name && argument.Value.Value is string value)
            {
                return value;
            }
        }

        return null;
    }

    private static void Emit(SourceProductionContext context, EndpointModel? model)
    {
        if (model is null)
        {
            return;
        }

        foreach (var diagnostic in model.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }

        if (model.Source is null)
        {
            return;
        }

        context.AddSource(model.HintName, SourceText.From(model.Source, Encoding.UTF8));
    }

    private sealed record EndpointModel(
        string HintName,
        string? Source,
        ImmutableArray<Diagnostic> Diagnostics);
}
