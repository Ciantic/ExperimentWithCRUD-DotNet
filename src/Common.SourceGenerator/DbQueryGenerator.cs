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
/// Generates query contracts (<c>{Entity}Field</c>, <c>{Entity}OrderBy</c>,
/// <c>{Entity}Filter</c>, <c>{Entity}Include</c>, <c>{Entity}ReferenceInclude</c>,
/// <c>{Entity}Projection</c>, <c>{Entity}Query</c>) and EF Core query extensions
/// for types marked with <c>Common.Attributes.DbQueryableAttribute</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class DbQueryGenerator : IIncrementalGenerator
{
    internal const string DbQueryableAttributeName = "Common.Attributes.DbQueryableAttribute";
    internal const string DbQueryOpsAttributeName = "Common.Attributes.DbQueryOpsAttribute";
    internal const string DbOrderAttributeName = "Common.Attributes.DbOrderAttribute";
    internal const string DbIncludeAttributeName = "Common.Attributes.DbIncludeAttribute";
    private const string OpEnumName = "Common.Attributes.Op";

    private static readonly DiagnosticDescriptor GenericEntity = new(
        id: "DBQ001",
        title: "Queryable entity must not be generic",
        messageFormat: "Type '{0}' must not be generic to generate query contracts",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingKey = new(
        id: "DBQ002",
        title: "Queryable entity has no key",
        messageFormat: "Type '{0}' must have a property marked with [Key] or [PrimaryKey] to generate query contracts",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MultipleTenants = new(
        id: "DBQ003",
        title: "Queryable entity has multiple tenants",
        messageFormat: "Type '{0}' must have at most one property marked with [DbTenant]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NullableTenant = new(
        id: "DBQ004",
        title: "Queryable tenant property must be non-nullable",
        messageFormat: "Tenant property '{0}' on type '{1}' must be non-nullable",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidOpForType = new(
        id: "DBQ005",
        title: "Query operator is not valid for property type",
        messageFormat: "Operator '{0}' is not supported on property '{1}' of type '{2}'",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor IsNullOnNonNullable = new(
        id: "DBQ006",
        title: "IsNull operator requires a nullable property",
        messageFormat: "Operator 'IsNull' cannot be applied to non-nullable value property '{0}' on type '{1}'",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidInclude = new(
        id: "DBQ007",
        title: "DbInclude requires a queryable navigation target",
        messageFormat: "Property '{0}' on type '{1}' marked with [DbInclude] must be a navigation to a type marked with [DbQueryable]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var queryModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            DbQueryableAttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, _) => BuildModel(
                attributeContext.SemanticModel.Compilation,
                (INamedTypeSymbol)attributeContext.TargetSymbol));

        context.RegisterSourceOutput(
            queryModels,
            static (sourceContext, model) => Emit(sourceContext, model));
    }

    internal static bool HasIncludes(INamedTypeSymbol type)
    {
        foreach (var property in DbContractGenerator.GetAllProperties(type))
        {
            if (DbContractGenerator.IsCandidateProperty(property)
                && DbContractGenerator.HasAttribute(property, DbIncludeAttributeName)
                && TryGetNavigationTarget(property, out var target, out _)
                && target.GetAttributes().Any(a => DbContractGenerator.IsAttribute(a, DbQueryableAttributeName)))
            {
                return true;
            }
        }

        return false;
    }

    private static QueryModel? BuildModel(Compilation compilation, INamedTypeSymbol type)
    {
        if (!type.Locations.Any(location => location.IsInSource))
        {
            return null;
        }

        var hintName = DbContractGenerator.SanitizeHintName(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "_" + type.Name + "Query");

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var location = type.Locations.FirstOrDefault() ?? Location.None;

        if (type.TypeParameters.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(GenericEntity, location, type.Name));
        }

        var allProperties = DbContractGenerator.GetAllProperties(type).ToArray();
        var keyNames = DbContractGenerator.GetKeyNames(type, allProperties);

        if (keyNames.Count == 0)
        {
            diagnostics.Add(Diagnostic.Create(MissingKey, location, type.Name));
        }

        var tenantProperties = allProperties
            .Where(property => DbContractGenerator.HasAttribute(property, DbContractGenerator.DbTenantAttributeName))
            .ToArray();

        if (tenantProperties.Length > 1)
        {
            diagnostics.Add(Diagnostic.Create(MultipleTenants, location, type.Name));
        }

        foreach (var tenantProp in tenantProperties)
        {
            if (DbContractGenerator.IsNullable(tenantProp.Type))
            {
                diagnostics.Add(Diagnostic.Create(
                    NullableTenant,
                    tenantProp.Locations.FirstOrDefault() ?? location,
                    tenantProp.Name,
                    type.Name));
            }
        }

        var opEnumSymbol = compilation.GetTypeByMetadataName(OpEnumName);
        var opNamesByValue = new Dictionary<int, string>();
        if (opEnumSymbol is not null)
        {
            foreach (var member in opEnumSymbol.GetMembers().OfType<IFieldSymbol>())
            {
                if (member.HasConstantValue && member.ConstantValue is int intVal)
                {
                    opNamesByValue[intVal] = member.Name;
                }
            }
        }

        var fields = ImmutableArray.CreateBuilder<FieldModel>();
        var includes = ImmutableArray.CreateBuilder<IncludeModel>();
        var tenantProperty = tenantProperties.FirstOrDefault();

        foreach (var property in allProperties)
        {
            if (!DbContractGenerator.IsCandidateProperty(property)
                || DbContractGenerator.HasAttribute(property, DbContractGenerator.NotMappedAttributeName))
            {
                continue;
            }

            if (DbContractGenerator.HasAttribute(property, DbIncludeAttributeName))
            {
                var propLocation = property.Locations.FirstOrDefault() ?? location;
                if (!TryGetNavigationTarget(property, out var targetType, out var isCollection)
                    || !targetType.GetAttributes().Any(a => DbContractGenerator.IsAttribute(a, DbQueryableAttributeName)))
                {
                    diagnostics.Add(Diagnostic.Create(InvalidInclude, propLocation, property.Name, type.Name));
                    continue;
                }

                var targetNs = targetType.ContainingNamespace.IsGlobalNamespace
                    ? null
                    : targetType.ContainingNamespace.ToDisplayString();

                includes.Add(new IncludeModel(
                    PropertyName: property.Name,
                    JsonName: ToCamelCase(property.Name),
                    TargetEntityName: targetType.Name,
                    TargetFullType: targetType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    TargetNamespace: targetNs,
                    TargetHasIncludes: HasIncludes(targetType),
                    IsCollection: isCollection,
                    IsNullable: DbContractGenerator.IsNullable(property.Type)));
                continue;
            }

            if (DbContractGenerator.IsNavigation(property))
            {
                continue;
            }

            var isKey = keyNames.Contains(property.Name);
            var isTenant = SymbolEqualityComparer.Default.Equals(tenantProperty, property);
            var isOrderable = DbContractGenerator.HasAttribute(property, DbOrderAttributeName);
            var isString = property.Type.SpecialType == SpecialType.System_String;
            var collectionElement = GetPrimitiveCollectionElement(property.Type);
            var isCollectionProp = collectionElement is not null;
            var isNullable = DbContractGenerator.IsNullable(property.Type);
            var nonNullableType = GetNonNullableType(property.Type);

            var ops = GetQueryOps(property, opNamesByValue);
            var fieldLocation = property.Locations.FirstOrDefault() ?? location;

            foreach (var op in ops)
            {
                if (op == "IsNull" && property.Type.IsValueType && !isNullable)
                {
                    diagnostics.Add(Diagnostic.Create(IsNullOnNonNullable, fieldLocation, property.Name, type.Name));
                    continue;
                }

                if (op is "StartsWith" or "EndsWith" or "Like" or "ILike")
                {
                    if (!isString)
                    {
                        diagnostics.Add(Diagnostic.Create(
                            InvalidOpForType,
                            fieldLocation,
                            op,
                            property.Name,
                            property.Type.ToDisplayString()));
                    }
                }
                else if (op == "Contains")
                {
                    if (!isString && !isCollectionProp)
                    {
                        diagnostics.Add(Diagnostic.Create(
                            InvalidOpForType,
                            fieldLocation,
                            op,
                            property.Name,
                            property.Type.ToDisplayString()));
                    }
                }
                else if (isCollectionProp && op != "IsNull")
                {
                    diagnostics.Add(Diagnostic.Create(
                        InvalidOpForType,
                        fieldLocation,
                        op,
                        property.Name,
                        property.Type.ToDisplayString()));
                }
            }

            fields.Add(new FieldModel(
                Name: property.Name,
                JsonName: ToCamelCase(property.Name),
                FullType: property.Type.ToDisplayString(DbContractGenerator.TypeFormat),
                NonNullableType: nonNullableType.ToDisplayString(DbContractGenerator.TypeFormat),
                CollectionElementType: collectionElement?.ToDisplayString(DbContractGenerator.TypeFormat),
                IsKey: isKey,
                IsTenant: isTenant,
                IsOrderable: isOrderable,
                IsString: isString,
                IsCollection: isCollectionProp,
                Ops: ops));
        }

        var ns = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();

        return new QueryModel(
            HintName: hintName,
            Namespace: ns,
            EntityName: type.Name,
            EntityFullType: type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            TenantPropertyName: tenantProperty?.Name,
            Fields: fields.ToImmutable(),
            Includes: includes.ToImmutable(),
            Diagnostics: diagnostics.ToImmutable());
    }

    private static void Emit(SourceProductionContext context, QueryModel? model)
    {
        if (model is null)
        {
            return;
        }

        if (model.Diagnostics.Length > 0)
        {
            foreach (var diagnostic in model.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }

            if (model.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                return;
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();

        if (model.Namespace is not null)
        {
            sb.Append("namespace ").Append(model.Namespace).AppendLine(";");
            sb.AppendLine();
        }

        EmitFieldEnum(sb, model);
        EmitOrderTypes(sb, model);
        EmitFilterTypes(sb, model);
        EmitFilterConverter(sb, model);
        EmitIncludeTypes(sb, model);
        EmitProjection(sb, model);
        EmitQueryRecord(sb, model);
        EmitQueryExtensions(sb, model);

        context.AddSource(model.HintName, SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    private static void EmitFieldEnum(StringBuilder sb, QueryModel model)
    {
        var enumName = model.EntityName + "Field";
        var converterName = enumName + "JsonConverter";

        sb.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(converterName).AppendLine("))]");
        sb.Append("public enum ").AppendLine(enumName);
        sb.AppendLine("{");
        foreach (var field in model.Fields)
        {
            sb.Append("    ").Append(field.Name).AppendLine(",");
        }
        sb.AppendLine("}");
        sb.AppendLine();

        sb.Append("public sealed class ").Append(converterName)
            .Append(" : global::System.Text.Json.Serialization.JsonConverter<").Append(enumName).AppendLine(">");
        sb.AppendLine("{");
        sb.Append("    public override ").Append(enumName).AppendLine(" Read(");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Type typeToConvert,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (reader.TokenType != global::System.Text.Json.JsonTokenType.String)");
        sb.AppendLine("        {");
        sb.Append("            throw new global::System.Text.Json.JsonException(\"Expected a field name string for ")
            .Append(model.EntityName).AppendLine(".\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var raw = reader.GetString();");
        sb.AppendLine("        return raw switch");
        sb.AppendLine("        {");
        foreach (var field in model.Fields)
        {
            sb.Append("            ").Append(Quote(field.JsonName)).Append(" => ").Append(enumName).Append('.').Append(field.Name).AppendLine(",");
        }
        sb.Append("            _ => throw new global::System.Text.Json.JsonException($\"Unknown field '{raw}' on ")
            .Append(model.EntityName).AppendLine(".\"),");
        sb.AppendLine("        };");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public override void Write(");
        sb.AppendLine("        global::System.Text.Json.Utf8JsonWriter writer,");
        sb.Append("        ").Append(enumName).AppendLine(" value,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        var name = value switch");
        sb.AppendLine("        {");
        foreach (var field in model.Fields)
        {
            sb.Append("            ").Append(enumName).Append('.').Append(field.Name).Append(" => ").Append(Quote(field.JsonName)).AppendLine(",");
        }
        sb.Append("            _ => throw new global::System.Text.Json.JsonException($\"Unknown field '{value}' on ")
            .Append(model.EntityName).AppendLine(".\"),");
        sb.AppendLine("        };");
        sb.AppendLine("        writer.WriteStringValue(name);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitOrderTypes(StringBuilder sb, QueryModel model)
    {
        var orderFields = model.Fields.Where(f => f.IsOrderable).ToArray();
        var enumName = model.EntityName + "OrderField";
        var orderByName = model.EntityName + "OrderBy";
        var converterName = orderByName + "JsonConverter";

        sb.Append("public enum ").AppendLine(enumName);
        sb.AppendLine("{");
        foreach (var field in orderFields)
        {
            sb.Append("    ").Append(field.Name).AppendLine(",");
        }
        sb.AppendLine("}");
        sb.AppendLine();

        sb.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(converterName).AppendLine("))]");
        sb.Append("public sealed record ").Append(orderByName).Append('(')
            .Append(enumName).Append(" Field, global::Common.Query.OrderDirection Direction);").AppendLine();
        sb.AppendLine();

        sb.Append("public sealed class ").Append(converterName)
            .Append(" : global::System.Text.Json.Serialization.JsonConverter<").Append(orderByName).AppendLine(">");
        sb.AppendLine("{");
        sb.Append("    public override ").Append(orderByName).AppendLine(" Read(");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Type typeToConvert,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (reader.TokenType != global::System.Text.Json.JsonTokenType.String)");
        sb.AppendLine("        {");
        sb.Append("            throw new global::System.Text.Json.JsonException(\"Expected an orderBy string (e.g. 'field asc' or 'field desc') for ")
            .Append(model.EntityName).AppendLine(".\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var raw = reader.GetString()?.Trim();");
        sb.AppendLine("        if (string.IsNullOrEmpty(raw))");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException(\"orderBy entry cannot be empty.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var parts = raw.Split(' ', global::System.StringSplitOptions.RemoveEmptyEntries);");
        sb.AppendLine("        if (parts.Length > 2)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Invalid orderBy syntax '{raw}'. Expected 'field asc' or 'field desc'.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var direction = global::Common.Query.OrderDirection.Asc;");
        sb.AppendLine("        if (parts.Length == 2)");
        sb.AppendLine("        {");
        sb.AppendLine("            direction = parts[1].ToLowerInvariant() switch");
        sb.AppendLine("            {");
        sb.AppendLine("                \"asc\" => global::Common.Query.OrderDirection.Asc,");
        sb.AppendLine("                \"desc\" => global::Common.Query.OrderDirection.Desc,");
        sb.AppendLine("                _ => throw new global::System.Text.Json.JsonException($\"Invalid orderBy direction '{parts[1]}'. Expected 'asc' or 'desc'.\"),");
        sb.AppendLine("            };");
        sb.AppendLine("        }");
        sb.AppendLine();
        if (orderFields.Length == 0)
        {
            sb.Append("        throw new global::System.Text.Json.JsonException($\"Ordering by '{parts[0]}' is not allowed on ")
                .Append(model.EntityName).AppendLine(".\");");
        }
        else
        {
            sb.AppendLine("        var field = parts[0] switch");
            sb.AppendLine("        {");
            foreach (var field in orderFields)
            {
                sb.Append("            ").Append(Quote(field.JsonName)).Append(" => ").Append(enumName).Append('.').Append(field.Name).AppendLine(",");
            }
            sb.Append("            _ => throw new global::System.Text.Json.JsonException($\"Ordering by '{parts[0]}' is not allowed on ")
                .Append(model.EntityName).AppendLine(".\"),");
            sb.AppendLine("        };");
            sb.AppendLine();
            sb.Append("        return new ").Append(orderByName).AppendLine("(field, direction);");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public override void Write(");
        sb.AppendLine("        global::System.Text.Json.Utf8JsonWriter writer,");
        sb.Append("        ").Append(orderByName).AppendLine(" value,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        if (orderFields.Length == 0)
        {
            sb.Append("        throw new global::System.Text.Json.JsonException(\"Ordering is not supported on ")
                .Append(model.EntityName).AppendLine(".\");");
        }
        else
        {
            sb.AppendLine("        var name = value.Field switch");
            sb.AppendLine("        {");
            foreach (var field in orderFields)
            {
                sb.Append("            ").Append(enumName).Append('.').Append(field.Name).Append(" => ").Append(Quote(field.JsonName)).AppendLine(",");
            }
            sb.Append("            _ => throw new global::System.Text.Json.JsonException($\"Unknown orderBy field '{value.Field}' on ")
                .Append(model.EntityName).AppendLine(".\"),");
            sb.AppendLine("        };");
            sb.AppendLine("        var dir = value.Direction == global::Common.Query.OrderDirection.Desc ? \"desc\" : \"asc\";");
            sb.AppendLine("        writer.WriteStringValue(name + \" \" + dir);");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitFilterTypes(StringBuilder sb, QueryModel model)
    {
        var filterable = model.Fields.Where(f => f.Ops.Length > 0).ToArray();
        var filterName = model.EntityName + "Filter";
        var converterName = filterName + "JsonConverter";

        foreach (var field in filterable)
        {
            var fieldFilterName = GetFieldFilterTypeName(model.EntityName, field.Name);
            if (field.Ops.Length == 1)
            {
                var opType = FormatOpRecordType(field, field.Ops[0]);
                sb.Append("public sealed record ").Append(fieldFilterName).Append('(').Append(opType).AppendLine(" Op);");
                sb.AppendLine();
            }
            else
            {
                var opUnionName = GetFieldOpUnionName(model.EntityName, field.Name);
                var opTypes = string.Join(", ", field.Ops.Select(op => FormatOpRecordType(field, op)));
                sb.Append("public union ").Append(opUnionName).Append('(').Append(opTypes).AppendLine(");");
                sb.Append("public sealed record ").Append(fieldFilterName).Append('(').Append(opUnionName).AppendLine(" Op);");
                sb.AppendLine();
            }
        }

        var unionCases = new List<string>
        {
            $"global::Common.Query.And<{filterName}>",
            $"global::Common.Query.Or<{filterName}>",
        };
        foreach (var field in filterable)
        {
            unionCases.Add(GetFieldFilterTypeName(model.EntityName, field.Name));
        }

        sb.Append("[global::System.Text.Json.Serialization.JsonConverter(typeof(").Append(converterName).AppendLine("))]");
        sb.Append("public union ").Append(filterName).Append('(').Append(string.Join(", ", unionCases)).AppendLine(");");
        sb.AppendLine();
    }

    private static void EmitFilterConverter(StringBuilder sb, QueryModel model)
    {
        var filterable = model.Fields.Where(f => f.Ops.Length > 0).ToArray();
        var filterName = model.EntityName + "Filter";
        var converterName = filterName + "JsonConverter";

        sb.Append("public sealed class ").Append(converterName)
            .Append(" : global::System.Text.Json.Serialization.JsonConverter<").Append(filterName).AppendLine(">");
        sb.AppendLine("{");
        sb.Append("    public override ").Append(filterName).AppendLine(" Read(");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Type typeToConvert,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        var nodeCount = 0;");
        sb.AppendLine("        return ReadFilterObject(ref reader, options, depth: 0, ref nodeCount);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public override void Write(");
        sb.AppendLine("        global::System.Text.Json.Utf8JsonWriter writer,");
        sb.Append("        ").Append(filterName).AppendLine(" value,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        throw new global::System.NotSupportedException(\"Serializing query filters is not supported.\");");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.Append("    private static ").Append(filterName).AppendLine(" ReadFilterObject(");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options,");
        sb.AppendLine("        int depth,");
        sb.AppendLine("        ref int nodeCount)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (depth > global::Common.Query.QueryDefaults.MaxFilterDepth)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException(\"Filter nesting depth exceeds the maximum allowed.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        if (reader.TokenType != global::System.Text.Json.JsonTokenType.StartObject)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException(\"Expected a JSON object for filters.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.Append("        var clauses = new global::System.Collections.Generic.List<").Append(filterName).AppendLine(">();");
        sb.AppendLine("        while (reader.Read())");
        sb.AppendLine("        {");
        sb.AppendLine("            if (reader.TokenType == global::System.Text.Json.JsonTokenType.EndObject)");
        sb.AppendLine("            {");
        sb.AppendLine("                break;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            if (reader.TokenType != global::System.Text.Json.JsonTokenType.PropertyName)");
        sb.AppendLine("            {");
        sb.AppendLine("                throw new global::System.Text.Json.JsonException(\"Expected a property name in filter object.\");");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            var rawKey = reader.GetString()!;");
        sb.AppendLine("            if (!reader.Read())");
        sb.AppendLine("            {");
        sb.AppendLine("                throw new global::System.Text.Json.JsonException(\"Unexpected end of JSON in filter object.\");");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            if (++nodeCount > global::Common.Query.QueryDefaults.MaxFilterNodes)");
        sb.AppendLine("            {");
        sb.AppendLine("                throw new global::System.Text.Json.JsonException(\"Filter exceeds the maximum allowed number of clauses.\");");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            if (rawKey == \"and\")");
        sb.AppendLine("            {");
        sb.AppendLine("                var nested = ReadFilterArray(ref reader, options, depth + 1, ref nodeCount, \"and\");");
        sb.Append("                clauses.Add(new ").Append(filterName).Append("(new global::Common.Query.And<").Append(filterName).AppendLine(">(nested)));");
        sb.AppendLine("                continue;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            if (rawKey == \"or\")");
        sb.AppendLine("            {");
        sb.AppendLine("                var nested = ReadFilterArray(ref reader, options, depth + 1, ref nodeCount, \"or\");");
        sb.Append("                clauses.Add(new ").Append(filterName).Append("(new global::Common.Query.Or<").Append(filterName).AppendLine(">(nested)));");
        sb.AppendLine("                continue;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            clauses.Add(ReadFieldPredicate(rawKey, ref reader, options));");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return clauses.Count == 1");
        sb.AppendLine("            ? clauses[0]");
        sb.Append("            : new ").Append(filterName).Append("(new global::Common.Query.And<").Append(filterName).AppendLine(">(clauses));");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.Append("    private static global::System.Collections.Generic.List<").Append(filterName).AppendLine("> ReadFilterArray(");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options,");
        sb.AppendLine("        int depth,");
        sb.AppendLine("        ref int nodeCount,");
        sb.AppendLine("        string combinator)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (reader.TokenType != global::System.Text.Json.JsonTokenType.StartArray)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Expected an array for '{combinator}'.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.Append("        var items = new global::System.Collections.Generic.List<").Append(filterName).AppendLine(">();");
        sb.AppendLine("        while (reader.Read())");
        sb.AppendLine("        {");
        sb.AppendLine("            if (reader.TokenType == global::System.Text.Json.JsonTokenType.EndArray)");
        sb.AppendLine("            {");
        sb.AppendLine("                break;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            items.Add(ReadFilterObject(ref reader, options, depth, ref nodeCount));");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        if (items.Count == 0)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"'{combinator}' array cannot be empty.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return items;");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.Append("    private static ").Append(filterName).AppendLine(" ReadFieldPredicate(");
        sb.AppendLine("        string rawKey,");
        sb.AppendLine("        ref global::System.Text.Json.Utf8JsonReader reader,");
        sb.AppendLine("        global::System.Text.Json.JsonSerializerOptions options)");
        sb.AppendLine("    {");
        sb.AppendLine("        var separator = rawKey.IndexOf(\"__\", global::System.StringComparison.Ordinal);");
        sb.AppendLine("        string fieldName;");
        sb.AppendLine("        string opName;");
        sb.AppendLine("        if (separator < 0)");
        sb.AppendLine("        {");
        sb.AppendLine("            fieldName = rawKey;");
        sb.AppendLine("            opName = reader.TokenType == global::System.Text.Json.JsonTokenType.Null ? \"isNull\" : \"eq\";");
        sb.AppendLine("        }");
        sb.AppendLine("        else");
        sb.AppendLine("        {");
        sb.AppendLine("            fieldName = rawKey.Substring(0, separator);");
        sb.AppendLine("            opName = rawKey.Substring(separator + 2);");
        sb.AppendLine("        }");
        sb.AppendLine();

        if (filterable.Length == 0)
        {
            sb.Append("        throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' is not allowed on ")
                .Append(model.EntityName).AppendLine(".\");");
        }
        else
        {
            sb.AppendLine("        switch (fieldName)");
            sb.AppendLine("        {");
            foreach (var field in filterable)
            {
                var fieldFilterName = GetFieldFilterTypeName(model.EntityName, field.Name);
                sb.Append("            case ").Append(Quote(field.JsonName)).AppendLine(":");
                sb.AppendLine("                switch (opName)");
                sb.AppendLine("                {");
                foreach (var op in field.Ops)
                {
                    var opJsonName = ToOpJsonName(op);
                    sb.Append("                    case ").Append(Quote(opJsonName)).AppendLine(":");
                    EmitOpReadCase(sb, model.EntityName, filterName, fieldFilterName, field, op);
                }
                sb.AppendLine("                    default:");
                sb.Append("                        throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' is not allowed on ")
                    .Append(model.EntityName).AppendLine(".\");");
                sb.AppendLine("                }");
            }
            sb.AppendLine("            default:");
            sb.Append("                throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' is not allowed on ")
                .Append(model.EntityName).AppendLine(".\");");
            sb.AppendLine("        }");
        }

        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private static T ReadNonNull<T>(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Text.Json.JsonSerializerOptions options, string rawKey)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (reader.TokenType == global::System.Text.Json.JsonTokenType.Null)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' does not accept null.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var value = global::System.Text.Json.JsonSerializer.Deserialize<T>(ref reader, options);");
        sb.AppendLine("        if (value is null)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' does not accept null.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return value;");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private static T[] ReadArray<T>(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Text.Json.JsonSerializerOptions options, string rawKey)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (reader.TokenType != global::System.Text.Json.JsonTokenType.StartArray)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' requires a JSON array.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        var list = new global::System.Collections.Generic.List<T>();");
        sb.AppendLine("        while (reader.Read())");
        sb.AppendLine("        {");
        sb.AppendLine("            if (reader.TokenType == global::System.Text.Json.JsonTokenType.EndArray)");
        sb.AppendLine("            {");
        sb.AppendLine("                break;");
        sb.AppendLine("            }");
        sb.AppendLine();
        sb.AppendLine("            list.Add(ReadNonNull<T>(ref reader, options, rawKey));");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return list.ToArray();");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    private static global::Common.Query.Between<T> ReadBetween<T>(ref global::System.Text.Json.Utf8JsonReader reader, global::System.Text.Json.JsonSerializerOptions options, string rawKey)");
        sb.AppendLine("    {");
        sb.AppendLine("        var bounds = ReadArray<T>(ref reader, options, rawKey);");
        sb.AppendLine("        if (bounds.Length != 2)");
        sb.AppendLine("        {");
        sb.AppendLine("            throw new global::System.Text.Json.JsonException($\"Filter '{rawKey}' requires an array of exactly 2 values [min, max].\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return new global::Common.Query.Between<T>(bounds[0], bounds[1]);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitIncludeTypes(StringBuilder sb, QueryModel model)
    {
        var fieldEnumName = model.EntityName + "Field";
        var refIncludeName = model.EntityName + "ReferenceInclude";
        var includeName = model.EntityName + "Include";
        var hasIncludes = model.Includes.Length > 0;

        sb.Append("public sealed record ").AppendLine(refIncludeName);
        sb.AppendLine("{");
        sb.Append("    public global::System.Collections.Generic.IReadOnlyList<").Append(fieldEnumName).AppendLine(">? Select { get; init; }");
        if (hasIncludes)
        {
            sb.AppendLine();
            sb.Append("    public ").Append(includeName).AppendLine("? Include { get; init; }");
        }
        sb.AppendLine();
        sb.AppendLine("    public void CollectIncludedPermissions(global::System.Collections.Generic.ISet<string> permissions)");
        sb.AppendLine("    {");
        if (hasIncludes)
        {
            sb.AppendLine("        Include?.CollectIncludedPermissions(permissions);");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public global::System.Collections.Generic.IEnumerable<global::System.ComponentModel.DataAnnotations.ValidationResult> ValidateIncludeTree(int depth, int maxDepth)");
        sb.AppendLine("    {");
        if (hasIncludes)
        {
            sb.AppendLine("        if (Include is not null)");
            sb.AppendLine("        {");
            sb.AppendLine("            foreach (var error in Include.ValidateIncludeTree(depth, maxDepth))");
            sb.AppendLine("            {");
            sb.AppendLine("                yield return error;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
        }
        else
        {
            sb.AppendLine("        yield break;");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public bool ExceedsLimit(int maxLimit) =>");
        sb.AppendLine(hasIncludes ? "        Include?.ExceedsLimit(maxLimit) ?? false;" : "        false;");
        sb.AppendLine();
        sb.AppendLine("    public bool HasCollectionIncludes() =>");
        sb.AppendLine(hasIncludes ? "        Include?.HasCollectionIncludes() ?? false;" : "        false;");
        sb.AppendLine("}");
        sb.AppendLine();

        if (!hasIncludes)
        {
            return;
        }

        sb.Append("public sealed record ").AppendLine(includeName);
        sb.AppendLine("{");
        foreach (var inc in model.Includes)
        {
            var propType = inc.IsCollection
                ? QualifyType(inc.TargetNamespace, inc.TargetEntityName + "Query")
                : QualifyType(inc.TargetNamespace, inc.TargetEntityName + "ReferenceInclude");
            sb.Append("    public ").Append(propType).Append("? ").Append(inc.PropertyName).AppendLine(" { get; init; }");
            sb.AppendLine();
        }

        sb.AppendLine("    public void CollectIncludedPermissions(global::System.Collections.Generic.ISet<string> permissions)");
        sb.AppendLine("    {");
        foreach (var inc in model.Includes)
        {
            var perm = EndpointPermissions.For(inc.TargetEntityName, EndpointPermissions.QueryAction);
            sb.Append("        if (").Append(inc.PropertyName).AppendLine(" is not null)");
            sb.AppendLine("        {");
            sb.Append("            permissions.Add(").Append(Quote(perm)).AppendLine(");");
            sb.Append("            ").Append(inc.PropertyName).AppendLine(".CollectIncludedPermissions(permissions);");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    public global::System.Collections.Generic.IEnumerable<global::System.ComponentModel.DataAnnotations.ValidationResult> ValidateIncludeTree(int depth, int maxDepth)");
        sb.AppendLine("    {");
        foreach (var inc in model.Includes)
        {
            sb.Append("        if (").Append(inc.PropertyName).AppendLine(" is not null)");
            sb.AppendLine("        {");
            sb.AppendLine("            if (depth > maxDepth)");
            sb.AppendLine("            {");
            sb.AppendLine("                yield return new global::System.ComponentModel.DataAnnotations.ValidationResult(");
            sb.AppendLine("                    $\"Include depth cannot exceed {maxDepth}.\",");
            sb.AppendLine("                    [\"Include\"]);");
            sb.AppendLine("                yield break;");
            sb.AppendLine("            }");
            if (inc.IsCollection)
            {
                sb.Append("            foreach (var error in ").Append(inc.PropertyName)
                    .AppendLine(".Validate(new global::System.ComponentModel.DataAnnotations.ValidationContext(" + inc.PropertyName + ")))");
                sb.AppendLine("            {");
                sb.AppendLine("                yield return error;");
                sb.AppendLine("            }");
            }
            sb.Append("            foreach (var error in ").Append(inc.PropertyName).AppendLine(".ValidateIncludeTree(depth + 1, maxDepth))");
            sb.AppendLine("            {");
            sb.AppendLine("                yield return error;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    public bool ExceedsLimit(int maxLimit)");
        sb.AppendLine("    {");
        foreach (var inc in model.Includes)
        {
            sb.Append("        if (").Append(inc.PropertyName).Append(" is not null && ")
                .Append(inc.PropertyName).AppendLine(".ExceedsLimit(maxLimit))");
            sb.AppendLine("        {");
            sb.AppendLine("            return true;");
            sb.AppendLine("        }");
        }
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    public bool HasCollectionIncludes()");
        sb.AppendLine("    {");
        foreach (var inc in model.Includes)
        {
            if (inc.IsCollection)
            {
                sb.Append("        if (").Append(inc.PropertyName).AppendLine(" is not null)");
                sb.AppendLine("        {");
                sb.AppendLine("            return true;");
                sb.AppendLine("        }");
            }
            else
            {
                sb.Append("        if (").Append(inc.PropertyName).Append(" is not null && ")
                    .Append(inc.PropertyName).AppendLine(".HasCollectionIncludes())");
                sb.AppendLine("        {");
                sb.AppendLine("            return true;");
                sb.AppendLine("        }");
            }
        }
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitOpReadCase(
        StringBuilder sb,
        string entityName,
        string filterName,
        string fieldFilterName,
        FieldModel field,
        string op)
    {
        var opExpr = op switch
        {
            "Eq" => $"new global::Common.Query.Eq<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Neq" => $"new global::Common.Query.Neq<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Any" => $"new global::Common.Query.Any<{field.NonNullableType}>(ReadArray<{field.NonNullableType}>(ref reader, options, rawKey))",
            "NotAny" => $"new global::Common.Query.NotAny<{field.NonNullableType}>(ReadArray<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Gt" => $"new global::Common.Query.Gt<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Gte" => $"new global::Common.Query.Gte<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Lt" => $"new global::Common.Query.Lt<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Lte" => $"new global::Common.Query.Lte<{field.NonNullableType}>(ReadNonNull<{field.NonNullableType}>(ref reader, options, rawKey))",
            "Between" => $"ReadBetween<{field.NonNullableType}>(ref reader, options, rawKey)",
            "Contains" when field.IsCollection => $"new global::Common.Query.Contains<{field.CollectionElementType}>(ReadNonNull<{field.CollectionElementType}>(ref reader, options, rawKey))",
            "Contains" => "new global::Common.Query.Contains(ReadNonNull<string>(ref reader, options, rawKey))",
            "StartsWith" => "new global::Common.Query.StartsWith(ReadNonNull<string>(ref reader, options, rawKey))",
            "EndsWith" => "new global::Common.Query.EndsWith(ReadNonNull<string>(ref reader, options, rawKey))",
            "Like" => "new global::Common.Query.Like(ReadNonNull<string>(ref reader, options, rawKey))",
            "ILike" => "new global::Common.Query.ILike(ReadNonNull<string>(ref reader, options, rawKey))",
            "IsNull" => "new global::Common.Query.IsNull(separator < 0 ? true : ReadNonNull<bool>(ref reader, options, rawKey))",
            _ => throw new InvalidOperationException("Unsupported op: " + op),
        };

        var wrappedOp = field.Ops.Length == 1
            ? opExpr
            : $"new {GetFieldOpUnionName(entityName, field.Name)}({opExpr})";

        sb.Append("                        return new ").Append(filterName)
            .Append("(new ").Append(fieldFilterName).Append('(').Append(wrappedOp).AppendLine("));");
    }

    private static void EmitProjection(StringBuilder sb, QueryModel model)
    {
        var projectionName = model.EntityName + "Projection";

        sb.Append("public sealed record ").AppendLine(projectionName);
        sb.AppendLine("{");
        foreach (var field in model.Fields)
        {
            sb.Append("    public global::Common.Present<").Append(field.FullType).Append("> ")
                .Append(field.Name).AppendLine(" { get; init; } = new global::Common.Absent();");
        }
        foreach (var inc in model.Includes)
        {
            var targetProj = QualifyType(inc.TargetNamespace, inc.TargetEntityName + "Projection");
            var projPropType = inc.IsCollection
                ? $"global::System.Collections.Generic.List<{targetProj}>"
                : $"{targetProj}?";
            sb.Append("    public global::Common.Present<").Append(projPropType).Append("> ")
                .Append(inc.PropertyName).AppendLine(" { get; init; } = new global::Common.Absent();");
        }
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitQueryRecord(StringBuilder sb, QueryModel model)
    {
        var queryName = model.EntityName + "Query";
        var fieldEnumName = model.EntityName + "Field";
        var filterName = model.EntityName + "Filter";
        var orderByName = model.EntityName + "OrderBy";
        var includeName = model.EntityName + "Include";
        var hasTenant = model.TenantPropertyName is not null;
        var hasIncludes = model.Includes.Length > 0;

        sb.Append("public sealed partial record ").Append(queryName)
            .Append(" : global::System.ComponentModel.DataAnnotations.IValidatableObject, global::Common.Query.IQueryPermissionProvider");
        if (hasTenant)
        {
            sb.Append(", global::Common.Query.IQueryTenantProvider");
        }
        sb.AppendLine();
        sb.AppendLine("{");
        sb.Append("    public global::System.Collections.Generic.IReadOnlyList<").Append(fieldEnumName).AppendLine(">? Select { get; init; }");
        sb.AppendLine();
        if (hasIncludes)
        {
            sb.Append("    public ").Append(includeName).AppendLine("? Include { get; init; }");
            sb.AppendLine();
        }
        sb.Append("    public ").Append(filterName).AppendLine("? Filters { get; init; }");
        sb.AppendLine();
        sb.Append("    public global::System.Collections.Generic.IReadOnlyList<").Append(orderByName).AppendLine(">? OrderBy { get; init; }");
        sb.AppendLine();
        sb.AppendLine("    public int? Limit { get; init; }");
        sb.AppendLine();
        sb.AppendLine("    public int? Offset { get; init; }");
        sb.AppendLine();
        sb.AppendLine("    public global::System.Collections.Generic.IEnumerable<global::System.ComponentModel.DataAnnotations.ValidationResult> Validate(");
        sb.AppendLine("        global::System.ComponentModel.DataAnnotations.ValidationContext validationContext)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (Limit is < 1)");
        sb.AppendLine("        {");
        sb.AppendLine("            yield return new global::System.ComponentModel.DataAnnotations.ValidationResult(");
        sb.AppendLine("                \"Limit must be at least 1.\",");
        sb.AppendLine("                [nameof(Limit)]);");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        if (Offset is < 0)");
        sb.AppendLine("        {");
        sb.AppendLine("            yield return new global::System.ComponentModel.DataAnnotations.ValidationResult(");
        sb.AppendLine("                \"Offset must be non-negative.\",");
        sb.AppendLine("                [nameof(Offset)]);");
        sb.AppendLine("        }");
        if (hasIncludes)
        {
            sb.AppendLine();
            sb.AppendLine("        if (Include is not null)");
            sb.AppendLine("        {");
            sb.AppendLine("            foreach (var error in Include.ValidateIncludeTree(1, global::Common.Query.QueryDefaults.MaxIncludeDepth))");
            sb.AppendLine("            {");
            sb.AppendLine("                yield return error;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public void CollectIncludedPermissions(global::System.Collections.Generic.ISet<string> permissions)");
        sb.AppendLine("    {");
        if (hasIncludes)
        {
            sb.AppendLine("        Include?.CollectIncludedPermissions(permissions);");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public global::System.Collections.Generic.IEnumerable<global::System.ComponentModel.DataAnnotations.ValidationResult> ValidateIncludeTree(int depth, int maxDepth)");
        sb.AppendLine("    {");
        if (hasIncludes)
        {
            sb.AppendLine("        if (Include is not null)");
            sb.AppendLine("        {");
            sb.AppendLine("            foreach (var error in Include.ValidateIncludeTree(depth, maxDepth))");
            sb.AppendLine("            {");
            sb.AppendLine("                yield return error;");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
        }
        else
        {
            sb.AppendLine("        yield break;");
        }
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public bool ExceedsLimit(int maxLimit) =>");
        sb.AppendLine(hasIncludes
            ? "        Limit > maxLimit || (Include?.ExceedsLimit(maxLimit) ?? false);"
            : "        Limit > maxLimit;");
        sb.AppendLine();
        sb.AppendLine("    public bool HasCollectionIncludes() =>");
        sb.AppendLine(hasIncludes ? "        Include?.HasCollectionIncludes() ?? false;" : "        false;");

        if (hasTenant)
        {
            var tenantField = model.Fields.First(f => f.IsTenant);
            var tenantCanFilterEq = tenantField.Ops.Contains("Eq");
            var tenantCanFilterAny = tenantField.Ops.Contains("Any");

            sb.AppendLine();
            sb.AppendLine("    public global::System.Collections.Generic.IReadOnlyList<object> GetTopLevelTenantIds()");
            sb.AppendLine("    {");
            sb.AppendLine("        if (Filters is null)");
            sb.AppendLine("        {");
            sb.AppendLine("            return global::System.Array.Empty<object>();");
            sb.AppendLine("        }");
            sb.AppendLine();
            sb.AppendLine("        var result = new global::System.Collections.Generic.List<object>();");
            sb.AppendLine("        CollectTopLevelTenantIds(Filters.Value, result);");
            sb.AppendLine("        return result;");
            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    private static void CollectTopLevelTenantIds(");
            sb.Append("        ").Append(filterName).AppendLine(" filter,");
            sb.AppendLine("        global::System.Collections.Generic.List<object> result)");
            sb.AppendLine("    {");
            sb.AppendLine("        switch (filter.Value)");
            sb.AppendLine("        {");
            sb.Append("            case global::Common.Query.And<").Append(filterName).AppendLine("> and:");
            sb.AppendLine("                foreach (var clause in and.Clauses)");
            sb.AppendLine("                {");
            sb.AppendLine("                    CollectTopLevelTenantIds(clause, result);");
            sb.AppendLine("                }");
            sb.AppendLine("                break;");

            if (tenantCanFilterEq || tenantCanFilterAny)
            {
                var tenantFilterType = GetFieldFilterTypeName(model.EntityName, tenantField.Name);
                sb.Append("            case ").Append(tenantFilterType).AppendLine(" tenantFilter:");
                if (tenantField.Ops.Length == 1)
                {
                    if (tenantCanFilterEq)
                    {
                        sb.AppendLine("                result.Add(tenantFilter.Op.Value);");
                    }
                    else if (tenantCanFilterAny)
                    {
                        sb.AppendLine("                foreach (var tenantId in tenantFilter.Op.Values) { result.Add(tenantId); }");
                    }
                }
                else
                {
                    sb.AppendLine("                switch (tenantFilter.Op.Value)");
                    sb.AppendLine("                {");
                    if (tenantCanFilterEq)
                    {
                        sb.Append("                    case global::Common.Query.Eq<").Append(tenantField.NonNullableType).AppendLine("> eq:");
                        sb.AppendLine("                        result.Add(eq.Value);");
                        sb.AppendLine("                        break;");
                    }
                    if (tenantCanFilterAny)
                    {
                        sb.Append("                    case global::Common.Query.Any<").Append(tenantField.NonNullableType).AppendLine("> any:");
                        sb.AppendLine("                        foreach (var tenantId in any.Values) { result.Add(tenantId); }");
                        sb.AppendLine("                        break;");
                    }
                    sb.AppendLine("                }");
                }
                sb.AppendLine("                break;");
            }

            sb.AppendLine("        }");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void EmitQueryExtensions(StringBuilder sb, QueryModel model)
    {
        var extensionsName = model.EntityName + "QueryExtensions";
        var filterName = model.EntityName + "Filter";
        var fieldEnumName = model.EntityName + "Field";
        var orderFieldName = model.EntityName + "OrderField";
        var orderByName = model.EntityName + "OrderBy";
        var includeName = model.EntityName + "Include";
        var projectionName = model.EntityName + "Projection";
        var filterable = model.Fields.Where(f => f.Ops.Length > 0).ToArray();
        var orderFields = model.Fields.Where(f => f.IsOrderable).ToArray();
        var keyFields = model.Fields.Where(f => f.IsKey).ToArray();
        var hasIncludes = model.Includes.Length > 0;

        sb.Append("public static class ").AppendLine(extensionsName);
        sb.AppendLine("{");

        // BuildFilterExpression
        sb.Append("    public static global::System.Linq.Expressions.Expression<global::System.Func<")
            .Append(model.EntityFullType).AppendLine(", bool>>? BuildFilterExpression(");
        sb.Append("        ").Append(filterName).AppendLine("? filter)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (filter is null)");
        sb.AppendLine("        {");
        sb.AppendLine("            return null;");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.Append("        var parameter = global::System.Linq.Expressions.Expression.Parameter(typeof(")
            .Append(model.EntityFullType).AppendLine("), \"e\");");
        sb.AppendLine("        var body = BuildPredicate(parameter, filter.Value);");
        sb.AppendLine("        return body is null");
        sb.AppendLine("            ? null");
        sb.Append("            : global::System.Linq.Expressions.Expression.Lambda<global::System.Func<")
            .Append(model.EntityFullType).AppendLine(", bool>>(body, parameter);");
        sb.AppendLine("    }");
        sb.AppendLine();

        // ApplyFilter
        sb.Append("    public static global::System.Linq.IQueryable<").Append(model.EntityFullType).AppendLine("> ApplyFilter(");
        sb.Append("        this global::System.Linq.IQueryable<").Append(model.EntityFullType).AppendLine("> source,");
        sb.Append("        ").Append(filterName).AppendLine("? filter)");
        sb.AppendLine("    {");
        sb.AppendLine("        var lambda = BuildFilterExpression(filter);");
        sb.AppendLine("        return lambda is null ? source : global::System.Linq.Queryable.Where(source, lambda);");
        sb.AppendLine("    }");
        sb.AppendLine();

        // BuildPredicate
        sb.AppendLine("    private static global::System.Linq.Expressions.Expression? BuildPredicate(");
        sb.AppendLine("        global::System.Linq.Expressions.ParameterExpression parameter,");
        sb.Append("        ").Append(filterName).AppendLine(" filter)");
        sb.AppendLine("    {");
        sb.AppendLine("        switch (filter.Value)");
        sb.AppendLine("        {");
        sb.Append("            case global::Common.Query.And<").Append(filterName).AppendLine("> and:");
        sb.AppendLine("            {");
        sb.AppendLine("                global::System.Linq.Expressions.Expression? combined = null;");
        sb.AppendLine("                foreach (var clause in and.Clauses)");
        sb.AppendLine("                {");
        sb.AppendLine("                    var next = BuildPredicate(parameter, clause);");
        sb.AppendLine("                    if (next is not null)");
        sb.AppendLine("                    {");
        sb.AppendLine("                        combined = combined is null ? next : global::System.Linq.Expressions.Expression.AndAlso(combined, next);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                return combined;");
        sb.AppendLine("            }");
        sb.Append("            case global::Common.Query.Or<").Append(filterName).AppendLine("> or:");
        sb.AppendLine("            {");
        sb.AppendLine("                global::System.Linq.Expressions.Expression? combined = null;");
        sb.AppendLine("                foreach (var clause in or.Clauses)");
        sb.AppendLine("                {");
        sb.AppendLine("                    var next = BuildPredicate(parameter, clause);");
        sb.AppendLine("                    if (next is not null)");
        sb.AppendLine("                    {");
        sb.AppendLine("                        combined = combined is null ? next : global::System.Linq.Expressions.Expression.OrElse(combined, next);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                return combined;");
        sb.AppendLine("            }");

        foreach (var field in filterable)
        {
            var fieldFilterType = GetFieldFilterTypeName(model.EntityName, field.Name);
            sb.Append("            case ").Append(fieldFilterType).AppendLine(" fieldFilter:");
            sb.AppendLine("            {");
            sb.Append("                var prop = global::System.Linq.Expressions.Expression.Property(parameter, ")
                .Append(Quote(field.Name)).AppendLine(");");
            if (field.Ops.Length == 1)
            {
                sb.Append("                return ").Append(FormatOpExpression(field, field.Ops[0], "fieldFilter.Op")).AppendLine(";");
            }
            else
            {
                sb.AppendLine("                return fieldFilter.Op.Value switch");
                sb.AppendLine("                {");
                foreach (var op in field.Ops)
                {
                    var opRecordType = FormatOpRecordType(field, op);
                    sb.Append("                    ").Append(opRecordType).Append(" op => ")
                        .Append(FormatOpExpression(field, op, "op")).AppendLine(",");
                }
                sb.AppendLine("                    _ => throw new global::System.InvalidOperationException(\"Unsupported filter operator.\"),");
                sb.AppendLine("                };");
            }
            sb.AppendLine("            }");
        }

        sb.AppendLine("            default:");
        sb.AppendLine("                throw new global::System.InvalidOperationException(\"Unsupported filter clause.\");");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine();

        // ApplyOrderBy (IQueryable)
        sb.Append("    public static global::System.Linq.IQueryable<").Append(model.EntityFullType).AppendLine("> ApplyOrderBy(");
        sb.Append("        this global::System.Linq.IQueryable<").Append(model.EntityFullType).AppendLine("> source,");
        sb.Append("        global::System.Collections.Generic.IReadOnlyList<").Append(orderByName).AppendLine(">? orderBy)");
        sb.AppendLine("    {");
        EmitOrderByBody(sb, orderFields, keyFields, orderFieldName, isEnumerable: false, model.EntityFullType);
        sb.AppendLine("    }");
        sb.AppendLine();

        // ApplyEnumerableOrderBy (Expression for nested collection includes)
        sb.AppendLine("    public static global::System.Linq.Expressions.Expression ApplyEnumerableOrderBy(");
        sb.AppendLine("        global::System.Linq.Expressions.Expression source,");
        sb.Append("        global::System.Collections.Generic.IReadOnlyList<").Append(orderByName).AppendLine(">? orderBy)");
        sb.AppendLine("    {");
        EmitOrderByBody(sb, orderFields, keyFields, orderFieldName, isEnumerable: true, model.EntityFullType);
        sb.AppendLine("    }");
        sb.AppendLine();

        // BuildProjectionBody
        sb.AppendLine("    public static global::System.Linq.Expressions.Expression BuildProjectionBody(");
        sb.AppendLine("        global::System.Linq.Expressions.Expression entityAccess,");
        sb.Append("        global::System.Collections.Generic.IReadOnlyList<").Append(fieldEnumName).AppendLine(">? select,");
        if (hasIncludes)
        {
            sb.Append("        ").Append(includeName).AppendLine("? include = null,");
        }
        sb.AppendLine("        int defaultLimit = global::Common.Query.QueryDefaults.DefaultLimit)");
        sb.AppendLine("    {");
        sb.AppendLine("        var bindings = new global::System.Collections.Generic.List<global::System.Linq.Expressions.MemberBinding>();");
        sb.Append("        var projectionType = typeof(").Append(projectionName).AppendLine(");");
        sb.AppendLine();
        sb.AppendLine("        if (select is null || select.Count == 0)");
        sb.AppendLine("        {");
        foreach (var field in model.Fields)
        {
            sb.Append("            bindings.Add(global::Common.Query.QueryExpressions.BindPresent<").Append(field.FullType)
                .Append(">(entityAccess, ").Append(Quote(field.Name))
                .Append(", projectionType.GetProperty(").Append(Quote(field.Name)).AppendLine(")!));");
        }
        sb.AppendLine("        }");
        sb.AppendLine("        else");
        sb.AppendLine("        {");
        sb.Append("            var seen = new global::System.Collections.Generic.HashSet<").Append(fieldEnumName).AppendLine(">();");
        sb.AppendLine("            foreach (var field in select)");
        sb.AppendLine("            {");
        sb.AppendLine("                if (!seen.Add(field))");
        sb.AppendLine("                {");
        sb.AppendLine("                    continue;");
        sb.AppendLine("                }");
        sb.AppendLine();
        sb.AppendLine("                switch (field)");
        sb.AppendLine("                {");
        foreach (var field in model.Fields)
        {
            sb.Append("                    case ").Append(fieldEnumName).Append('.').Append(field.Name).AppendLine(":");
            sb.Append("                        bindings.Add(global::Common.Query.QueryExpressions.BindPresent<").Append(field.FullType)
                .Append(">(entityAccess, ").Append(Quote(field.Name))
                .Append(", projectionType.GetProperty(").Append(Quote(field.Name)).AppendLine(")!));");
            sb.AppendLine("                        break;");
        }
        sb.AppendLine("                }");
        sb.AppendLine("            }");
        sb.AppendLine("        }");

        if (hasIncludes)
        {
            sb.AppendLine();
            sb.AppendLine("        if (include is not null)");
            sb.AppendLine("        {");
            foreach (var inc in model.Includes)
            {
                var targetExt = QualifyType(inc.TargetNamespace, inc.TargetEntityName + "QueryExtensions");
                var targetProj = QualifyType(inc.TargetNamespace, inc.TargetEntityName + "Projection");

                sb.Append("            if (include.").Append(inc.PropertyName).Append(" is { } inc").Append(inc.PropertyName).AppendLine(")");
                sb.AppendLine("            {");
                sb.Append("                var navAccess = global::System.Linq.Expressions.Expression.Property(entityAccess, ")
                    .Append(Quote(inc.PropertyName)).AppendLine(");");
                if (inc.IsCollection)
                {
                    sb.Append("                var childFilter = ").Append(targetExt).Append(".BuildFilterExpression(inc")
                        .Append(inc.PropertyName).AppendLine(".Filters);");
                    var includeArg = inc.TargetHasIncludes ? $", inc{inc.PropertyName}.Include" : "";
                    sb.Append("                var childProjection = ").Append(targetExt).Append(".BuildProjectionExpression(inc")
                        .Append(inc.PropertyName).Append(".Select").Append(includeArg).AppendLine(", defaultLimit);");
                    sb.Append("                var childExpr = global::Common.Query.QueryExpressions.BuildCollectionInclude<")
                        .Append(inc.TargetFullType).Append(", ").Append(targetProj).AppendLine(">(");
                    sb.AppendLine("                    navAccess,");
                    sb.AppendLine("                    childFilter,");
                    sb.Append("                    s => ").Append(targetExt).Append(".ApplyEnumerableOrderBy(s, inc")
                        .Append(inc.PropertyName).AppendLine(".OrderBy),");
                    sb.Append("                    inc").Append(inc.PropertyName).AppendLine(".Offset ?? 0,");
                    sb.Append("                    inc").Append(inc.PropertyName).AppendLine(".Limit ?? defaultLimit,");
                    sb.AppendLine("                    childProjection);");
                    sb.Append("                bindings.Add(global::Common.Query.QueryExpressions.BindPresentValue<global::System.Collections.Generic.List<")
                        .Append(targetProj).Append(">>(childExpr, projectionType.GetProperty(")
                        .Append(Quote(inc.PropertyName)).AppendLine(")!));");
                }
                else
                {
                    var includeArg = inc.TargetHasIncludes ? $", inc{inc.PropertyName}.Include" : "";
                    sb.Append("                var childBody = ").Append(targetExt).Append(".BuildProjectionBody(navAccess, inc")
                        .Append(inc.PropertyName).Append(".Select").Append(includeArg).AppendLine(", defaultLimit);");
                    sb.AppendLine("                global::System.Linq.Expressions.Expression refExpr = global::System.Linq.Expressions.Expression.Condition(");
                    sb.AppendLine("                    global::System.Linq.Expressions.Expression.Equal(navAccess, global::System.Linq.Expressions.Expression.Constant(null, navAccess.Type)),");
                    sb.Append("                    global::System.Linq.Expressions.Expression.Constant(null, typeof(").Append(targetProj).AppendLine(")),");
                    sb.AppendLine("                    childBody);");
                    sb.Append("                bindings.Add(global::Common.Query.QueryExpressions.BindPresentValue<")
                        .Append(targetProj).Append("?>(refExpr, projectionType.GetProperty(")
                        .Append(Quote(inc.PropertyName)).AppendLine(")!));");
                }
                sb.AppendLine("            }");
            }
            sb.AppendLine("        }");
        }

        sb.AppendLine();
        sb.AppendLine("        return global::System.Linq.Expressions.Expression.MemberInit(");
        sb.AppendLine("            global::System.Linq.Expressions.Expression.New(projectionType),");
        sb.AppendLine("            bindings);");
        sb.AppendLine("    }");
        sb.AppendLine();

        // BuildProjectionExpression
        sb.Append("    public static global::System.Linq.Expressions.Expression<global::System.Func<")
            .Append(model.EntityFullType).Append(", ").Append(projectionName).AppendLine(">> BuildProjectionExpression(");
        sb.Append("        global::System.Collections.Generic.IReadOnlyList<").Append(fieldEnumName).AppendLine(">? select,");
        if (hasIncludes)
        {
            sb.Append("        ").Append(includeName).AppendLine("? include = null,");
        }
        sb.AppendLine("        int defaultLimit = global::Common.Query.QueryDefaults.DefaultLimit)");
        sb.AppendLine("    {");
        sb.Append("        var parameter = global::System.Linq.Expressions.Expression.Parameter(typeof(")
            .Append(model.EntityFullType).AppendLine("), \"e\");");
        var bodyCallArgs = hasIncludes ? "parameter, select, include, defaultLimit" : "parameter, select, defaultLimit";
        sb.Append("        var body = BuildProjectionBody(").Append(bodyCallArgs).AppendLine(");");
        sb.Append("        return global::System.Linq.Expressions.Expression.Lambda<global::System.Func<")
            .Append(model.EntityFullType).Append(", ").Append(projectionName).AppendLine(">>(body, parameter);");
        sb.AppendLine("    }");
        sb.AppendLine();

        // Project
        sb.Append("    public static global::System.Linq.IQueryable<").Append(projectionName).AppendLine("> Project(");
        sb.Append("        this global::System.Linq.IQueryable<").Append(model.EntityFullType).AppendLine("> source,");
        sb.Append("        global::System.Collections.Generic.IReadOnlyList<").Append(fieldEnumName).AppendLine(">? select,");
        if (hasIncludes)
        {
            sb.Append("        ").Append(includeName).AppendLine("? include = null,");
        }
        sb.AppendLine("        int defaultLimit = global::Common.Query.QueryDefaults.DefaultLimit)");
        sb.AppendLine("    {");
        var exprCallArgs = hasIncludes ? "select, include, defaultLimit" : "select, defaultLimit";
        sb.Append("        var selector = BuildProjectionExpression(").Append(exprCallArgs).AppendLine(");");
        sb.AppendLine("        return global::System.Linq.Queryable.Select(source, selector);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
    }

    private static void EmitOrderByBody(
        StringBuilder sb,
        FieldModel[] orderFields,
        FieldModel[] keyFields,
        string orderFieldName,
        bool isEnumerable,
        string entityFullType)
    {
        var helperMethod = isEnumerable
            ? "global::Common.Query.QueryExpressions.ApplyEnumerableOrder"
            : "global::Common.Query.QueryExpressions.ApplyOrder";

        sb.AppendLine("        var isFirst = true;");
        foreach (var key in keyFields)
        {
            sb.Append("        var orderedBy").Append(key.Name).AppendLine(" = false;");
        }
        sb.AppendLine();
        if (orderFields.Length > 0)
        {
            sb.AppendLine("        if (orderBy is not null)");
            sb.AppendLine("        {");
            sb.AppendLine("            foreach (var item in orderBy)");
            sb.AppendLine("            {");
            sb.AppendLine("                switch (item.Field)");
            sb.AppendLine("                {");
            foreach (var field in orderFields)
            {
                sb.Append("                    case ").Append(orderFieldName).Append('.').Append(field.Name).AppendLine(":");
                if (isEnumerable)
                {
                    sb.Append("                        source = ").Append(helperMethod).Append('<')
                        .Append(entityFullType).Append(", ").Append(field.FullType)
                        .Append(">(source, e => e.").Append(field.Name).AppendLine(", item.Direction, isFirst);");
                }
                else
                {
                    sb.Append("                        source = ").Append(helperMethod)
                        .Append("(source, e => e.").Append(field.Name).AppendLine(", item.Direction, isFirst);");
                }
                if (field.IsKey)
                {
                    sb.Append("                        orderedBy").Append(field.Name).AppendLine(" = true;");
                }
                sb.AppendLine("                        isFirst = false;");
                sb.AppendLine("                        break;");
            }
            sb.AppendLine("                }");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine();
        }

        foreach (var key in keyFields)
        {
            sb.Append("        if (!orderedBy").Append(key.Name).AppendLine(")");
            sb.AppendLine("        {");
            if (isEnumerable)
            {
                sb.Append("            source = ").Append(helperMethod).Append('<')
                    .Append(entityFullType).Append(", ").Append(key.FullType)
                    .Append(">(source, e => e.").Append(key.Name).AppendLine(", global::Common.Query.OrderDirection.Asc, isFirst);");
            }
            else
            {
                sb.Append("            source = ").Append(helperMethod)
                    .Append("(source, e => e.").Append(key.Name).AppendLine(", global::Common.Query.OrderDirection.Asc, isFirst);");
            }
            sb.AppendLine("            isFirst = false;");
            sb.AppendLine("        }");
        }

        sb.AppendLine();
        sb.AppendLine("        return source;");
    }

    private static bool TryGetNavigationTarget(
        IPropertySymbol property,
        out INamedTypeSymbol targetType,
        out bool isCollection)
    {
        var type = property.Type;
        if (type.SpecialType == SpecialType.System_String)
        {
            targetType = null!;
            isCollection = false;
            return false;
        }

        if (type is IArrayTypeSymbol arrayType && arrayType.ElementType is INamedTypeSymbol arrayElem && arrayElem.TypeKind == TypeKind.Class)
        {
            targetType = arrayElem;
            isCollection = true;
            return true;
        }

        if (type is INamedTypeSymbol named && named.TypeArguments.Length == 1)
        {
            var def = named.OriginalDefinition.ToDisplayString();
            if (def is "System.Collections.Generic.List<T>"
                or "System.Collections.Generic.IList<T>"
                or "System.Collections.Generic.ICollection<T>"
                or "System.Collections.Generic.IEnumerable<T>"
                or "System.Collections.Generic.IReadOnlyList<T>"
                or "System.Collections.Generic.IReadOnlyCollection<T>")
            {
                if (named.TypeArguments[0] is INamedTypeSymbol elem && elem.TypeKind == TypeKind.Class)
                {
                    targetType = elem;
                    isCollection = true;
                    return true;
                }
            }
        }

        if (type is INamedTypeSymbol refType && refType.TypeKind == TypeKind.Class)
        {
            targetType = refType;
            isCollection = false;
            return true;
        }

        targetType = null!;
        isCollection = false;
        return false;
    }

    private static string QualifyType(string? ns, string typeName) =>
        ns is null ? "global::" + typeName : "global::" + ns + "." + typeName;

    private static string FormatOpExpression(FieldModel field, string op, string opVar) =>
        op switch
        {
            "Eq" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.Equal, {opVar}.Value)",
            "Neq" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.NotEqual, {opVar}.Value)",
            "Any" => $"global::Common.Query.QueryExpressions.In(prop, {opVar}.Values)",
            "NotAny" => $"global::Common.Query.QueryExpressions.NotIn(prop, {opVar}.Values)",
            "Gt" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.GreaterThan, {opVar}.Value)",
            "Gte" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.GreaterThanOrEqual, {opVar}.Value)",
            "Lt" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.LessThan, {opVar}.Value)",
            "Lte" => $"global::Common.Query.QueryExpressions.Compare(prop, global::System.Linq.Expressions.ExpressionType.LessThanOrEqual, {opVar}.Value)",
            "Between" => $"global::Common.Query.QueryExpressions.Between(prop, {opVar}.Min, {opVar}.Max)",
            "Contains" when field.IsCollection => $"global::Common.Query.QueryExpressions.CollectionContains(prop, {opVar}.Value)",
            "Contains" => $"global::Common.Query.QueryExpressions.StringContains(prop, {opVar}.Value)",
            "StartsWith" => $"global::Common.Query.QueryExpressions.StringStartsWith(prop, {opVar}.Value)",
            "EndsWith" => $"global::Common.Query.QueryExpressions.StringEndsWith(prop, {opVar}.Value)",
            "Like" => $"global::Common.Query.QueryExpressions.Like(prop, {opVar}.Value)",
            "ILike" => $"global::Common.Query.QueryExpressions.ILike(prop, {opVar}.Value)",
            "IsNull" => $"global::Common.Query.QueryExpressions.IsNull(prop, {opVar}.Value)",
            _ => throw new InvalidOperationException("Unsupported op: " + op),
        };

    private static string FormatOpRecordType(FieldModel field, string op) =>
        op switch
        {
            "Eq" => $"global::Common.Query.Eq<{field.NonNullableType}>",
            "Neq" => $"global::Common.Query.Neq<{field.NonNullableType}>",
            "Any" => $"global::Common.Query.Any<{field.NonNullableType}>",
            "NotAny" => $"global::Common.Query.NotAny<{field.NonNullableType}>",
            "Gt" => $"global::Common.Query.Gt<{field.NonNullableType}>",
            "Gte" => $"global::Common.Query.Gte<{field.NonNullableType}>",
            "Lt" => $"global::Common.Query.Lt<{field.NonNullableType}>",
            "Lte" => $"global::Common.Query.Lte<{field.NonNullableType}>",
            "Between" => $"global::Common.Query.Between<{field.NonNullableType}>",
            "Contains" when field.IsCollection => $"global::Common.Query.Contains<{field.CollectionElementType}>",
            "Contains" => "global::Common.Query.Contains",
            "StartsWith" => "global::Common.Query.StartsWith",
            "EndsWith" => "global::Common.Query.EndsWith",
            "Like" => "global::Common.Query.Like",
            "ILike" => "global::Common.Query.ILike",
            "IsNull" => "global::Common.Query.IsNull",
            _ => throw new InvalidOperationException("Unsupported op: " + op),
        };

    private static string GetFieldFilterTypeName(string entityName, string propertyName) =>
        entityName + propertyName + "Filter";

    private static string GetFieldOpUnionName(string entityName, string propertyName) =>
        entityName + propertyName + "FilterOp";

    private static ImmutableArray<string> GetQueryOps(
        IPropertySymbol property,
        Dictionary<int, string> opNamesByValue)
    {
        var attribute = property.GetAttributes()
            .FirstOrDefault(a => DbContractGenerator.IsAttribute(a, DbQueryOpsAttributeName));

        if (attribute is null || attribute.ConstructorArguments.Length == 0)
        {
            return ImmutableArray<string>.Empty;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var builder = ImmutableArray.CreateBuilder<string>();
        var arg = attribute.ConstructorArguments[0];

        if (arg.Kind == TypedConstantKind.Array)
        {
            foreach (var item in arg.Values)
            {
                if (item.Value is int intVal && opNamesByValue.TryGetValue(intVal, out var name) && seen.Add(name))
                {
                    builder.Add(name);
                }
            }
        }
        else if (arg.Value is int scalarVal && opNamesByValue.TryGetValue(scalarVal, out var scalarName) && seen.Add(scalarName))
        {
            builder.Add(scalarName);
        }

        return builder.ToImmutable();
    }

    private static ITypeSymbol GetNonNullableType(ITypeSymbol type)
    {
        if (type.IsValueType
            && type is INamedTypeSymbol named
            && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return named.TypeArguments[0];
        }

        return type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
    }

    private static ITypeSymbol? GetPrimitiveCollectionElement(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return null;
        }

        if (type is IArrayTypeSymbol arrayType)
        {
            return arrayType.ElementType;
        }

        if (type is INamedTypeSymbol named && named.TypeArguments.Length == 1)
        {
            var def = named.OriginalDefinition.ToDisplayString();
            if (def is "System.Collections.Generic.List<T>"
                or "System.Collections.Generic.IList<T>"
                or "System.Collections.Generic.ICollection<T>"
                or "System.Collections.Generic.IEnumerable<T>"
                or "System.Collections.Generic.IReadOnlyList<T>"
                or "System.Collections.Generic.IReadOnlyCollection<T>")
            {
                return named.TypeArguments[0];
            }
        }

        return null;
    }

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || char.IsLower(name[0]))
        {
            return name;
        }

        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static string ToOpJsonName(string opName) =>
        opName switch
        {
            "ILike" => "iLike",
            _ => ToCamelCase(opName),
        };

    private static string Quote(string value) =>
        SymbolDisplay.FormatLiteral(value, quote: true);

    private sealed record QueryModel(
        string HintName,
        string? Namespace,
        string EntityName,
        string EntityFullType,
        string? TenantPropertyName,
        ImmutableArray<FieldModel> Fields,
        ImmutableArray<IncludeModel> Includes,
        ImmutableArray<Diagnostic> Diagnostics);

    private sealed record FieldModel(
        string Name,
        string JsonName,
        string FullType,
        string NonNullableType,
        string? CollectionElementType,
        bool IsKey,
        bool IsTenant,
        bool IsOrderable,
        bool IsString,
        bool IsCollection,
        ImmutableArray<string> Ops);

    private sealed record IncludeModel(
        string PropertyName,
        string JsonName,
        string TargetEntityName,
        string TargetFullType,
        string? TargetNamespace,
        bool TargetHasIncludes,
        bool IsCollection,
        bool IsNullable);
}
