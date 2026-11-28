using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Common.SourceGenerator;

/// <summary>
/// Generates a GET query controller for an entity marked with
/// <c>Common.Attributes.QueryableEndpointAttribute</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class QueryEndpointGenerator : IIncrementalGenerator
{
    private const string QueryableEndpointAttributeName = "Common.Attributes.QueryableEndpointAttribute";
    private const int FallbackDefaultLimit = 50;
    private const int FallbackMaxLimit = 200;

    private static readonly DiagnosticDescriptor NotQueryable = new(
        id: "DBQE001",
        title: "Query endpoint requires a queryable entity",
        messageFormat: "Type '{0}' must be marked with [DbQueryable] to generate a query endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingDbContext = new(
        id: "DBQE002",
        title: "Query endpoint requires a DbContext",
        messageFormat: "Type '{0}' must specify a DbContext type in [QueryableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingRoute = new(
        id: "DBQE003",
        title: "Query endpoint requires a route",
        messageFormat: "Type '{0}' must specify a non-empty route in [QueryableEndpoint]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor GenericEntity = new(
        id: "DBQE004",
        title: "Query endpoint does not support generic entities",
        messageFormat: "Type '{0}' must not be generic to generate a query endpoint",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidLimits = new(
        id: "DBQE005",
        title: "Query endpoint requires valid limits",
        messageFormat: "Type '{0}' has invalid query limits (DefaultLimit={1}, MaxLimit={2}); both must be >= 1 and DefaultLimit <= MaxLimit",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var endpointModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            QueryableEndpointAttributeName,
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
            ?? type.Name + "QueryController";
        var hintName = DbContractGenerator.SanitizeHintName(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "_" + controllerName);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var location = type.Locations.FirstOrDefault() ?? Location.None;

        if (type.TypeParameters.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(GenericEntity, location, type.Name));
        }

        if (!type.GetAttributes().Any(current => DbContractGenerator.IsAttribute(current, DbQueryGenerator.DbQueryableAttributeName)))
        {
            diagnostics.Add(Diagnostic.Create(NotQueryable, location, type.Name));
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

        var defaultLimit = GetNamedInt(attribute, "DefaultLimit") ?? FallbackDefaultLimit;
        var maxLimit = GetNamedInt(attribute, "MaxLimit") ?? FallbackMaxLimit;

        if (defaultLimit < 1 || maxLimit < 1 || defaultLimit > maxLimit)
        {
            diagnostics.Add(Diagnostic.Create(InvalidLimits, location, type.Name, defaultLimit, maxLimit));
        }

        if (diagnostics.Count > 0)
        {
            return new EndpointModel(hintName, null, diagnostics.ToImmutable());
        }

        var allProperties = DbContractGenerator.GetAllProperties(type).ToArray();
        var tenantProperty = allProperties.FirstOrDefault(
            property => DbContractGenerator.HasAttribute(property, DbContractGenerator.DbTenantAttributeName));

        var entityNamespace = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();

        var controllerNamespace = GetNamedString(attribute, "Namespace")
            ?? (entityNamespace is null ? "Controllers" : entityNamespace + ".Controllers");
        var operationId = GetNamedString(attribute, "OperationId")
            ?? char.ToLowerInvariant(type.Name[0]) + type.Name.Substring(1) + "Query";

        var source = GenerateController(
            controllerNamespace,
            controllerName,
            route!,
            operationId,
            type,
            entityNamespace,
            dbContextType!,
            tenantProperty?.Name,
            defaultLimit,
            maxLimit);

        return new EndpointModel(hintName, source, ImmutableArray<Diagnostic>.Empty);
    }

    private static string GenerateController(
        string controllerNamespace,
        string controllerName,
        string route,
        string operationId,
        INamedTypeSymbol entityType,
        string? entityNamespace,
        INamedTypeSymbol dbContextType,
        string? tenantPropertyName,
        int defaultLimit,
        int maxLimit)
    {
        var entityFullType = entityType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var dbContextFullType = dbContextType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var queryType = entityNamespace is null
            ? "global::" + entityType.Name + "Query"
            : "global::" + entityNamespace + "." + entityType.Name + "Query";
        var extensionsType = entityNamespace is null
            ? "global::" + entityType.Name + "QueryExtensions"
            : "global::" + entityNamespace + "." + entityType.Name + "QueryExtensions";
        var projectionType = entityNamespace is null
            ? "global::" + entityType.Name + "Projection"
            : "global::" + entityNamespace + "." + entityType.Name + "Projection";
        var permission = EndpointPermissions.For(entityType.Name, EndpointPermissions.QueryAction);

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Linq;");
        sb.AppendLine("using System.Threading;");
        sb.AppendLine("using System.Threading.Tasks;");
        sb.AppendLine("using Common.Authorization;");
        sb.AppendLine("using Common.Query;");
        sb.AppendLine("using Microsoft.AspNetCore.Authorization;");
        sb.AppendLine("using Microsoft.AspNetCore.Http;");
        sb.AppendLine("using Microsoft.AspNetCore.Mvc;");
        sb.AppendLine("using Microsoft.AspNetCore.Routing;");
        sb.AppendLine("using Microsoft.EntityFrameworkCore;");
        sb.AppendLine();
        sb.Append("namespace ").Append(controllerNamespace).AppendLine(";");
        sb.AppendLine();
        sb.AppendLine("[ApiController]");
        sb.Append("[Route(").Append(SymbolDisplay.FormatLiteral(route, quote: true)).AppendLine(")]");

        if (tenantPropertyName is not null)
        {
            sb.AppendLine("[Authorize]");
            sb.Append("[TenantPermission(")
                .Append(SymbolDisplay.FormatLiteral(permission, quote: true))
                .Append(", TenantProperty = ")
                .Append(SymbolDisplay.FormatLiteral(tenantPropertyName, quote: true))
                .AppendLine(")]");
        }
        else
        {
            sb.Append("[Authorize(Policy = ")
                .Append(SymbolDisplay.FormatLiteral(permission, quote: true))
                .AppendLine(")]");
        }

        sb.Append("public sealed partial class ").Append(controllerName)
            .Append('(').Append(dbContextFullType).AppendLine(" dbContext) : ControllerBase");
        sb.AppendLine("{");
        sb.AppendLine("    [HttpGet]");
        sb.Append("    [EndpointName(").Append(SymbolDisplay.FormatLiteral(operationId, quote: true)).AppendLine(")]");
        sb.Append("    [ProducesResponseType<IReadOnlyList<").Append(projectionType).AppendLine(">>(StatusCodes.Status200OK)]");
        sb.AppendLine("    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]");
        sb.AppendLine("    public async Task<IActionResult> QueryAsync(");
        sb.Append("        [ModelBinder(typeof(QueryPayloadModelBinder<").Append(queryType).Append(">))] ")
            .Append(queryType).AppendLine(" query,");
        sb.AppendLine("        CancellationToken cancellationToken)");
        sb.AppendLine("    {");
        var hasIncludes = DbQueryGenerator.HasIncludes(entityType);

        sb.Append("        if (query.ExceedsLimit(").Append(maxLimit).AppendLine("))");
        sb.AppendLine("        {");
        sb.AppendLine("            return BadRequest(new ProblemDetails");
        sb.AppendLine("            {");
        sb.Append("                Title = \"Limit cannot exceed ").Append(maxLimit).AppendLine(".\",");
        sb.AppendLine("            });");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.Append("        var limit = query.Limit ?? ").Append(defaultLimit).AppendLine(";");
        sb.AppendLine("        var offset = query.Offset ?? 0;");
        sb.AppendLine();
        sb.Append("        var baseQuery = dbContext.Set<").Append(entityFullType).AppendLine(">().AsNoTracking();");
        sb.AppendLine("        if (query.HasCollectionIncludes())");
        sb.AppendLine("        {");
        sb.AppendLine("            baseQuery = baseQuery.AsSplitQuery();");
        sb.AppendLine("        }");
        sb.Append("        baseQuery = ").Append(extensionsType).AppendLine(".ApplyFilter(baseQuery, query.Filters);");
        sb.Append("        baseQuery = ").Append(extensionsType).AppendLine(".ApplyOrderBy(baseQuery, query.OrderBy);");
        sb.AppendLine("        var paged = baseQuery.Skip(offset).Take(limit);");
        if (hasIncludes)
        {
            sb.Append("        var items = await ").Append(extensionsType)
                .Append(".Project(paged, query.Select, query.Include, ").Append(defaultLimit).AppendLine(").ToListAsync(cancellationToken);");
        }
        else
        {
            sb.Append("        var items = await ").Append(extensionsType)
                .Append(".Project(paged, query.Select, ").Append(defaultLimit).AppendLine(").ToListAsync(cancellationToken);");
        }
        sb.AppendLine();
        sb.AppendLine("        return Ok(items);");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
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

        if (model.Source is not null)
        {
            context.AddSource(model.HintName, SourceText.From(model.Source, Encoding.UTF8));
        }
    }

    private static string? GetNamedString(AttributeData attribute, string name)
    {
        foreach (var named in attribute.NamedArguments)
        {
            if (named.Key == name && named.Value.Value is string value && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static int? GetNamedInt(AttributeData attribute, string name)
    {
        foreach (var named in attribute.NamedArguments)
        {
            if (named.Key == name && named.Value.Value is int value)
            {
                return value;
            }
        }

        return null;
    }

    private sealed record EndpointModel(
        string HintName,
        string? Source,
        ImmutableArray<Diagnostic> Diagnostics);
}
