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
/// Generates a PATCH controller for an entity marked with
/// <c>Common.Attributes.PatchableEndpointAttribute</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class PatchEndpointGenerator : IIncrementalGenerator
{
    private const string PatchableEndpointAttributeName = "Common.Attributes.PatchableEndpointAttribute";
    private const string PatchableAttributeName = DbContractGenerator.DbPatchableAttributeName;
    private const string DbVersionAttributeName = DbContractGenerator.DbVersionAttributeName;
    private const string DbTenantAttributeName = DbContractGenerator.DbTenantAttributeName;
    private const string DbCreatedAtAttributeName = DbContractGenerator.DbCreatedAtAttributeName;
    private const string DbUpdatedAtAttributeName = DbContractGenerator.DbUpdatedAtAttributeName;
    private const string NotMappedAttributeName = DbContractGenerator.NotMappedAttributeName;

    private static readonly DiagnosticDescriptor NotPatchable = new(
        id: "DBE001",
        title: "Patch endpoint requires a patchable entity",
        messageFormat: "Type '{0}' must be marked with [DbPatchable] to generate a patch endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingDbContext = new(
        id: "DBE002",
        title: "Patch endpoint requires a DbContext",
        messageFormat: "Type '{0}' must specify a DbContext type in [PatchableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingRoute = new(
        id: "DBE003",
        title: "Patch endpoint requires a route",
        messageFormat: "Type '{0}' must specify a non-empty route in [PatchableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidKey = new(
        id: "DBE004",
        title: "Patch endpoint requires a single key",
        messageFormat: "Type '{0}' must have exactly one key property to generate a patch endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingTenant = new(
        id: "DBE005",
        title: "Patch endpoint requires a tenant",
        messageFormat: "Type '{0}' must have a property marked with [DbTenant] to generate a patch endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingVersion = new(
        id: "DBE006",
        title: "Patch endpoint requires a version",
        messageFormat: "Type '{0}' must have a property marked with [DbVersion] to generate a patch endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor GenericEntity = new(
        id: "DBE007",
        title: "Patch endpoint does not support generic entities",
        messageFormat: "Type '{0}' must not be generic to generate a patch endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var endpointModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            PatchableEndpointAttributeName,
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
            ?? type.Name + "PatchController";
        var hintName = DbContractGenerator.SanitizeHintName(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "_" + controllerName);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var location = type.Locations.FirstOrDefault() ?? Location.None;

        if (type.TypeParameters.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(GenericEntity, location, type.Name));
        }

        if (!type.GetAttributes().Any(current => DbContractGenerator.IsAttribute(current, PatchableAttributeName)))
        {
            diagnostics.Add(Diagnostic.Create(NotPatchable, location, type.Name));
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

        var versionProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbVersionAttributeName));

        if (versionProperty is null)
        {
            diagnostics.Add(Diagnostic.Create(MissingVersion, location, type.Name));
        }

        if (diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
        {
            return new EndpointModel(hintName, Source: null, diagnostics.ToImmutable());
        }

        var patchableProperties = allProperties
            .Where(DbContractGenerator.IsCandidateProperty)
            .Where(property => !keyNames.Contains(property.Name))
            .Where(property => !DbContractGenerator.HasAttribute(property, DbVersionAttributeName))
            .Where(property => !DbContractGenerator.HasAttribute(property, DbTenantAttributeName))
            .Where(property => !DbContractGenerator.HasAttribute(property, DbCreatedAtAttributeName))
            .Where(property => !DbContractGenerator.HasAttribute(property, DbUpdatedAtAttributeName))
            .Where(property => !DbContractGenerator.HasAttribute(property, NotMappedAttributeName))
            .Where(property => !DbContractGenerator.IsDatabaseGenerated(
                property,
                DbContractGenerator.DatabaseGeneratedComputed))
            .Where(property => !DbContractGenerator.IsDatabaseGenerated(
                property,
                DbContractGenerator.DatabaseGeneratedIdentity))
            .Where(property => !DbContractGenerator.IsNavigation(property))
            .ToArray();

        var updatedAtProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbUpdatedAtAttributeName));

        var source = BuildSource(
            type,
            dbContextType!,
            route!,
            controllerName,
            GetNamedString(attribute, "Namespace") ?? type.ContainingAssembly.Name + ".Controllers",
            GetNamedString(attribute, "OperationId") ?? char.ToLowerInvariant(type.Name[0]) + type.Name.Substring(1) + "Patch",
            keyProperty!,
            tenantProperty!,
            versionProperty!,
            updatedAtProperty,
            patchableProperties);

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
        IPropertySymbol versionProperty,
        IPropertySymbol? updatedAtProperty,
        IReadOnlyList<IPropertySymbol> patchableProperties)
    {
        var entityType = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var patchType = entityType + "Patch";
        var dbContextTypeName = dbContextType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var keyType = keyProperty.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var tenantType = tenantProperty.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var keyName = DbContractGenerator.EscapeIdentifier(keyProperty.Name);
        var tenantName = DbContractGenerator.EscapeIdentifier(tenantProperty.Name);
        var versionName = DbContractGenerator.EscapeIdentifier(versionProperty.Name);
        var entityName = type.Name;
        var permission = EndpointPermissions.For(entityName, EndpointPermissions.PatchAction);

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();
        source.AppendLine("using System;");
        source.AppendLine("using System.Collections.Generic;");
        source.AppendLine("using System.Linq.Expressions;");
        source.AppendLine("using System.Threading;");
        source.AppendLine("using System.Threading.Tasks;");
        source.AppendLine("using Common;");
        source.AppendLine("using Common.Authorization;");
        source.AppendLine("using Microsoft.AspNetCore.Authorization;");
        source.AppendLine("using Microsoft.AspNetCore.Http;");
        source.AppendLine("using Microsoft.AspNetCore.Mvc;");
        source.AppendLine("using Microsoft.AspNetCore.Routing;");
        source.AppendLine("using Microsoft.EntityFrameworkCore;");
        source.AppendLine("using Microsoft.EntityFrameworkCore.Query;");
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
        source.AppendLine("    [HttpPatch]");
        source.Append("    [EndpointName(").Append(SymbolDisplay.FormatLiteral(operationId, quote: true)).AppendLine(")]");
        source.AppendLine("    [ProducesResponseType(StatusCodes.Status204NoContent)]");
        source.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]");
        source.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]");
        source.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]");
        source.AppendLine("    public async Task<IActionResult> PatchAsync(");
        source.Append("        [FromBody] ").Append(patchType).AppendLine("[] patches,");
        source.AppendLine("        CancellationToken cancellationToken)");
        source.AppendLine("    {");
        source.AppendLine("        if (patches is null || patches.Length == 0)");
        source.AppendLine("        {");
        source.AppendLine("            return BadRequest(new ProblemDetails");
        source.AppendLine("            {");
        source.AppendLine("                Title = \"No " + entityName + " records to patch.\",");
        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.Append("        var uniqueKeys = new HashSet<(").Append(tenantType).Append(' ').Append(tenantName).Append(", ").Append(keyType).Append(' ').Append(keyName).AppendLine(")>();");
        source.AppendLine();
        source.AppendLine("        foreach (var patch in patches)");
        source.AppendLine("        {");
        source.Append("            if (!uniqueKeys.Add((patch.").Append(tenantName).Append(", patch.").Append(keyName).AppendLine(")))");
        source.AppendLine("            {");
        source.AppendLine("                return BadRequest(new ProblemDetails");
        source.AppendLine("                {");
        source.AppendLine("                    Title = \"Duplicate " + entityName + " in patch request.\",");
        source.Append("                    Detail = patch.").Append(keyName).AppendLine(".ToString(),");
        source.AppendLine("                });");
        source.AppendLine("            }");
        source.AppendLine("        }");
        source.AppendLine();
        source.AppendLine("        await using var transaction = await Common.Persistence.DatabaseFacadeExtensions.BeginOrSavepointAsync(dbContext.Database, cancellationToken);");
        source.AppendLine();
        source.Append("        var missing = new List<").Append(keyType).AppendLine(">();");
        source.Append("        var conflicts = new List<").Append(keyType).AppendLine(">();");
        source.AppendLine("        var updatedAt = DateTimeOffset.UtcNow;");
        source.AppendLine();
        source.AppendLine("        foreach (var patch in patches)");
        source.AppendLine("        {");
        source.Append("            var affected = await dbContext.Set<").Append(entityType).AppendLine(">()");
        source.AppendLine("                .Where(invoice =>");
        source.Append("                    invoice.").Append(keyName).Append(" == patch.").Append(keyName).AppendLine();
        source.Append("                    && invoice.").Append(tenantName).Append(" == patch.").Append(tenantName).AppendLine();
        source.Append("                    && invoice.").Append(versionName).Append(" == patch.").Append(versionName).AppendLine(")");
        source.AppendLine("                .ExecuteUpdateAsync(");
        source.AppendLine("                    setters =>");
        source.AppendLine("                    {");

        foreach (var property in patchableProperties)
        {
            var propertyName = DbContractGenerator.EscapeIdentifier(property.Name);
            source.Append("                        SetIfPresent(setters, invoice => invoice.")
                .Append(propertyName)
                .Append(", patch.")
                .Append(propertyName)
                .AppendLine(");");
        }

        if (updatedAtProperty is not null)
        {
            var updatedAtName = DbContractGenerator.EscapeIdentifier(updatedAtProperty.Name);
            source.Append("                        setters.SetProperty(invoice => invoice.")
                .Append(updatedAtName)
                .AppendLine(", updatedAt);");
        }

        source.Append("                        setters.SetProperty(invoice => invoice.")
            .Append(versionName)
            .AppendLine(", invoice => invoice." + versionName + " + 1);");
        source.AppendLine("                    },");
        source.AppendLine("                    cancellationToken);");
        source.AppendLine();
        source.AppendLine("            if (affected == 1)");
        source.AppendLine("            {");
        source.AppendLine("                continue;");
        source.AppendLine("            }");
        source.AppendLine();
        source.Append("            var exists = await dbContext.Set<").Append(entityType).AppendLine(">().AnyAsync(");
        source.Append("                invoice => invoice.").Append(keyName).Append(" == patch.").Append(keyName).AppendLine();
        source.Append("                    && invoice.").Append(tenantName).Append(" == patch.").Append(tenantName).AppendLine(",");
        source.AppendLine("                cancellationToken);");
        source.AppendLine();
        source.AppendLine("            if (exists)");
        source.AppendLine("            {");
        source.AppendLine("                conflicts.Add(patch." + keyName + ");");
        source.AppendLine("            }");
        source.AppendLine("            else");
        source.AppendLine("            {");
        source.AppendLine("                missing.Add(patch." + keyName + ");");
        source.AppendLine("            }");
        source.AppendLine("        }");
        source.AppendLine();
        source.AppendLine("        if (missing.Count > 0)");
        source.AppendLine("        {");
        source.AppendLine("            return NotFound(new ProblemDetails");
        source.AppendLine("            {");
        source.AppendLine("                Title = \"" + entityName + " not found.\",");
        source.AppendLine("                Detail = string.Join(\", \", missing),");
        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.AppendLine("        if (conflicts.Count > 0)");
        source.AppendLine("        {");
        source.AppendLine("            return Conflict(new ProblemDetails");
        source.AppendLine("            {");
        source.AppendLine("                Title = \"" + entityName + " version conflict.\",");
        source.AppendLine("                Detail = string.Join(\", \", conflicts),");
        source.AppendLine("            });");
        source.AppendLine("        }");
        source.AppendLine();
        source.AppendLine("        await transaction.CommitAsync(cancellationToken);");
        source.AppendLine();
        source.AppendLine("        return NoContent();");
        source.AppendLine("    }");
        source.AppendLine();
        source.Append("    private static void SetIfPresent<TProperty>(").AppendLine();
        source.Append("        UpdateSettersBuilder<").Append(entityType).AppendLine("> setters,");
        source.Append("        Expression<Func<").Append(entityType).Append(", TProperty>> property,").AppendLine();
        source.AppendLine("        Present<TProperty> patch)");
        source.AppendLine("    {");
        source.AppendLine("        if (patch.Value is Value<TProperty> value)");
        source.AppendLine("        {");
        source.AppendLine("            setters.SetProperty(property, value.Content);");
        source.AppendLine("        }");
        source.AppendLine("    }");
        source.AppendLine("}");

        return source.ToString();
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
