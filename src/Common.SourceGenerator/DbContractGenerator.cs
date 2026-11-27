using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Common.SourceGenerator;

/// <summary>
/// Generates patch and insert contracts for types marked with
/// <c>Common.Attributes.DbPatchableAttribute</c> and
/// <c>Common.Attributes.DbInsertableAttribute</c>.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class DbContractGenerator : IIncrementalGenerator
{
    internal const string DbPatchableAttributeName = "Common.Attributes.DbPatchableAttribute";
    private const string DbInsertableAttributeName = "Common.Attributes.DbInsertableAttribute";
    internal const string DbVersionAttributeName = "Common.Attributes.DbVersionAttribute";
    internal const string DbTenantAttributeName = "Common.Attributes.DbTenantAttribute";
    internal const string DbCreatedAtAttributeName = "Common.Attributes.DbCreatedAtAttribute";
    internal const string DbUpdatedAtAttributeName = "Common.Attributes.DbUpdatedAtAttribute";
    private const string DbDeletedAtAttributeName = "Common.Attributes.DbDeletedAtAttribute";
    private const string KeyAttributeName = "System.ComponentModel.DataAnnotations.KeyAttribute";
    private const string PrimaryKeyAttributeName = "Microsoft.EntityFrameworkCore.PrimaryKeyAttribute";
    private const string RequiredAttributeName = "System.ComponentModel.DataAnnotations.RequiredAttribute";
    private const string ValidationAttributeName = "System.ComponentModel.DataAnnotations.ValidationAttribute";
    private const string ValidatableObjectInterfaceName = "System.ComponentModel.DataAnnotations.IValidatableObject";
    internal const string NotMappedAttributeName = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";
    private const string DatabaseGeneratedAttributeName = "System.ComponentModel.DataAnnotations.Schema.DatabaseGeneratedAttribute";

    internal const int DatabaseGeneratedIdentity = 1;
    internal const int DatabaseGeneratedComputed = 2;

    internal static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly DiagnosticDescriptor MissingKey = new(
        id: "DBC001",
        title: "Generated entity has no key",
        messageFormat: "Type '{0}' must have a property marked with [Key] or [PrimaryKey] to generate contracts",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MissingVersion = new(
        id: "DBC002",
        title: "Patchable entity has no version",
        messageFormat: "Patchable type '{0}' must have exactly one property marked with [DbVersion]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MultipleVersions = new(
        id: "DBC003",
        title: "Entity has multiple versions",
        messageFormat: "Type '{0}' must have at most one property marked with [DbVersion]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MultipleTenants = new(
        id: "DBC004",
        title: "Entity has multiple tenants",
        messageFormat: "Type '{0}' must have at most one property marked with [DbTenant]",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NullableTenant = new(
        id: "DBC005",
        title: "Tenant property must be non-nullable",
        messageFormat: "Tenant property '{0}' on type '{1}' must be non-nullable",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor GenericEntity = new(
        id: "DBC006",
        title: "Generic entities are not supported",
        messageFormat: "Type '{0}' must not be generic to generate contracts",
        category: "Common.SourceGenerator",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var patchModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            DbPatchableAttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, _) => BuildModel(
                attributeContext.SemanticModel.Compilation,
                (INamedTypeSymbol)attributeContext.TargetSymbol,
                isPatch: true));

        context.RegisterSourceOutput(
            patchModels,
            static (sourceContext, model) => Emit(sourceContext, model));

        var insertModels = context.SyntaxProvider.ForAttributeWithMetadataName(
            DbInsertableAttributeName,
            static (node, _) => node is TypeDeclarationSyntax,
            static (attributeContext, _) => BuildModel(
                attributeContext.SemanticModel.Compilation,
                (INamedTypeSymbol)attributeContext.TargetSymbol,
                isPatch: false));

        context.RegisterSourceOutput(
            insertModels,
            static (sourceContext, model) => Emit(sourceContext, model));
    }

    private static EntityModel? BuildModel(Compilation compilation, INamedTypeSymbol type, bool isPatch)
    {
        // A generator only emits into the compilation being built. Attribute
        // discovery can also see attributed types from referenced assemblies;
        // ignore those so contracts are generated once, next to their entity.
        if (!type.Locations.Any(location => location.IsInSource))
        {
            return null;
        }

        var generatedTypeName = type.Name + (isPatch ? "Patch" : "Insert");
        var hintName = SanitizeHintName(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "_" + generatedTypeName);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var properties = ImmutableArray.CreateBuilder<string>();
        var validations = ImmutableArray.CreateBuilder<string>();

        if (type.TypeParameters.Length > 0)
        {
            diagnostics.Add(Diagnostic.Create(
                GenericEntity,
                type.Locations.FirstOrDefault() ?? Location.None,
                type.Name));
        }

        var allProperties = GetAllProperties(type).ToArray();
        var keyNames = GetKeyNames(type, allProperties);

        if (keyNames.Count == 0)
        {
            diagnostics.Add(Diagnostic.Create(
                MissingKey,
                type.Locations.FirstOrDefault() ?? Location.None,
                type.Name));
        }

        var versionProperties = allProperties
            .Where(property => HasAttribute(property, DbVersionAttributeName))
            .ToArray();

        if (versionProperties.Length > 1)
        {
            diagnostics.Add(Diagnostic.Create(
                MultipleVersions,
                type.Locations.FirstOrDefault() ?? Location.None,
                type.Name));
        }

        if (isPatch && versionProperties.Length == 0)
        {
            diagnostics.Add(Diagnostic.Create(
                MissingVersion,
                type.Locations.FirstOrDefault() ?? Location.None,
                type.Name));
        }

        var tenantProperties = allProperties
            .Where(property => HasAttribute(property, DbTenantAttributeName))
            .ToArray();

        if (tenantProperties.Length > 1)
        {
            diagnostics.Add(Diagnostic.Create(
                MultipleTenants,
                type.Locations.FirstOrDefault() ?? Location.None,
                type.Name));
        }

        foreach (var tenantProperty in tenantProperties)
        {
            if (!IsNullable(tenantProperty.Type))
            {
                continue;
            }

            diagnostics.Add(Diagnostic.Create(
                NullableTenant,
                tenantProperty.Locations.FirstOrDefault() ?? Location.None,
                tenantProperty.Name,
                type.Name));
        }

        var version = versionProperties.FirstOrDefault();
        var tenant = tenantProperties.FirstOrDefault();

        foreach (var property in allProperties)
        {
            if (!IsCandidateProperty(property))
            {
                continue;
            }

            var isKey = keyNames.Contains(property.Name);
            var isVersion = SymbolEqualityComparer.Default.Equals(version, property);
            var isTenant = SymbolEqualityComparer.Default.Equals(tenant, property);
            var isCreatedAt = HasAttribute(property, DbCreatedAtAttributeName);
            var isUpdatedAt = HasAttribute(property, DbUpdatedAtAttributeName);
            var isDeletedAt = HasAttribute(property, DbDeletedAtAttributeName);

            var validationAttributes = GetValidationAttributes(property);
            var insertAttributes = isPatch
                ? null
                : validationAttributes
                    .Select(attribute => RenderAttributeUsage(attribute, compilation))
                    .ToArray();
            var validationCreations = isPatch
                ? validationAttributes
                    .Select(attribute => RenderAttributeCreation(attribute, compilation))
                    .ToArray()
                : Array.Empty<string>();

            if (isKey)
            {
                var makeNullable = !isPatch && IsDatabaseGenerated(property, DatabaseGeneratedIdentity);
                AddProperty(
                    properties,
                    property,
                    FormatType(property.Type, compilation, makeNullable),
                    required: !makeNullable,
                    present: false,
                    attributes: insertAttributes);
                AddInsertRequiredValidation(validations, property, isPatch);
                continue;
            }

            if (isVersion)
            {
                if (!isPatch)
                {
                    continue;
                }

                AddProperty(
                    properties,
                    property,
                    FormatType(property.Type, compilation, makeNullable: false),
                    required: true,
                    present: false);
                continue;
            }

            if (isTenant)
            {
                AddProperty(
                    properties,
                    property,
                    FormatType(property.Type, compilation, makeNullable: false),
                    required: true,
                    present: false,
                    attributes: insertAttributes);
                AddInsertRequiredValidation(validations, property, isPatch);
                continue;
            }

            if (isCreatedAt || isUpdatedAt)
            {
                if (isPatch)
                {
                    continue;
                }

                AddProperty(
                    properties,
                    property,
                    FormatType(property.Type, compilation, makeNullable: true),
                    required: false,
                    present: false,
                    attributes: insertAttributes);
                continue;
            }

            if (isDeletedAt)
            {
                if (isPatch)
                {
                    AddProperty(
                        properties,
                        property,
                        "global::Common.Present<" + FormatType(property.Type, compilation, makeNullable: false) + ">",
                        required: false,
                        present: true);
                    AddValidation(
                        validations,
                        property,
                        compilation,
                        validationCreations,
                        IsValidatableValueObject(property.Type));
                }
                else
                {
                    AddProperty(
                        properties,
                        property,
                        FormatType(property.Type, compilation, makeNullable: true),
                        required: false,
                        present: false,
                        attributes: insertAttributes);
                }

                continue;
            }

            if (HasAttribute(property, NotMappedAttributeName)
                || IsDatabaseGenerated(property, DatabaseGeneratedComputed)
                || IsDatabaseGenerated(property, DatabaseGeneratedIdentity)
                || IsNavigation(property))
            {
                continue;
            }

            if (isPatch)
            {
                AddProperty(
                    properties,
                    property,
                    "global::Common.Present<" + FormatType(property.Type, compilation, makeNullable: false) + ">",
                    required: false,
                    present: true);
                AddValidation(
                    validations,
                    property,
                    compilation,
                    validationCreations,
                    IsValidatableValueObject(property.Type));
            }
            else
            {
                var required = IsRequiredForInsert(property);
                var emptyWhenOmitted = IsNonEmptyableCollection(property);
                AddProperty(
                    properties,
                    property,
                    FormatType(property.Type, compilation, makeNullable: !required),
                    required: required && !emptyWhenOmitted,
                    present: false,
                    attributes: insertAttributes,
                    initializer: emptyWhenOmitted ? "[]" : null);
                AddRequiredValidation(validations, property);
            }
        }

        if (!isPatch)
        {
            foreach (var property in GetInsertProperties(type))
            {
                if (IsValidatableValueObject(property.Type))
                {
                    AddValueObjectValidation(validations, property);
                }
            }
        }

        return new EntityModel(
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            generatedTypeName,
            hintName,
            properties.ToImmutable(),
            validations.ToImmutable(),
            diagnostics.ToImmutable());
    }

    private static void Emit(SourceProductionContext context, EntityModel? model)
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

            if (model.Diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
            {
                return;
            }
        }

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/>");
        source.AppendLine("#nullable enable");
        source.AppendLine();

        if (model.Namespace is not null)
        {
            source.Append("namespace ").Append(model.Namespace).AppendLine(";");
            source.AppendLine();
        }

        source.Append("public sealed partial record ")
            .Append(model.GeneratedTypeName)
            .AppendLine(" : global::System.ComponentModel.DataAnnotations.IValidatableObject");
        source.AppendLine("{");

        foreach (var property in model.Properties)
        {
            source.AppendLine(property);
            source.AppendLine();
        }

        source.AppendLine("    public global::System.Collections.Generic.IEnumerable<global::System.ComponentModel.DataAnnotations.ValidationResult> Validate(");
        source.AppendLine("        global::System.ComponentModel.DataAnnotations.ValidationContext validationContext)");
        source.AppendLine("    {");

        if (model.Validations.Length == 0)
        {
            source.AppendLine("        yield break;");
        }
        else
        {
            foreach (var validation in model.Validations)
            {
                source.AppendLine(validation);
            }
        }

        source.AppendLine("    }");
        source.AppendLine("}");

        context.AddSource(model.HintName, SourceText.From(source.ToString(), Encoding.UTF8));
    }

    internal static IEnumerable<IPropertySymbol> GetAllProperties(INamedTypeSymbol type)
    {
        var hierarchy = new Stack<INamedTypeSymbol>();
        for (var current = type; current is not null; current = current.BaseType)
        {
            hierarchy.Push(current);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);

        while (hierarchy.Count > 0)
        {
            foreach (var property in hierarchy.Pop().GetMembers().OfType<IPropertySymbol>())
            {
                if (seen.Add(property.Name))
                {
                    yield return property;
                }
            }
        }
    }

    internal static HashSet<string> GetKeyNames(
        INamedTypeSymbol type,
        IEnumerable<IPropertySymbol> properties)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var property in properties)
        {
            if (HasAttribute(property, KeyAttributeName))
            {
                keys.Add(property.Name);
            }
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            var primaryKey = current.GetAttributes()
                .FirstOrDefault(attribute => IsAttribute(attribute, PrimaryKeyAttributeName));

            if (primaryKey is null)
            {
                continue;
            }

            foreach (var argument in primaryKey.ConstructorArguments)
            {
                if (argument.Kind == TypedConstantKind.Array)
                {
                    foreach (var value in argument.Values)
                    {
                        if (value.Value is string name)
                        {
                            keys.Add(name);
                        }
                    }

                    continue;
                }

                if (argument.Value is string scalarName)
                {
                    keys.Add(scalarName);
                }
            }
        }

        return keys;
    }

    internal static bool IsCandidateProperty(IPropertySymbol property) =>
        property.DeclaredAccessibility == Accessibility.Public
        && !property.IsStatic
        && !property.IsIndexer;

    /// <summary>
    /// Returns the entity properties that appear on the generated insert contract.
    /// Keep this in sync with the insert branch of <see cref="BuildModel"/>.
    /// </summary>
    internal static IEnumerable<IPropertySymbol> GetInsertProperties(INamedTypeSymbol type)
    {
        var allProperties = GetAllProperties(type).ToArray();
        var keyNames = GetKeyNames(type, allProperties);

        foreach (var property in allProperties)
        {
            if (!IsCandidateProperty(property))
            {
                continue;
            }

            if (keyNames.Contains(property.Name))
            {
                yield return property;
                continue;
            }

            if (HasAttribute(property, DbVersionAttributeName))
            {
                continue;
            }

            if (HasAttribute(property, DbTenantAttributeName)
                || HasAttribute(property, DbCreatedAtAttributeName)
                || HasAttribute(property, DbUpdatedAtAttributeName)
                || HasAttribute(property, DbDeletedAtAttributeName))
            {
                yield return property;
                continue;
            }

            if (HasAttribute(property, NotMappedAttributeName)
                || IsDatabaseGenerated(property, DatabaseGeneratedComputed)
                || IsDatabaseGenerated(property, DatabaseGeneratedIdentity)
                || IsNavigation(property))
            {
                continue;
            }

            yield return property;
        }
    }

    private static bool IsRequiredForInsert(IPropertySymbol property)
    {
        if (property.IsRequired)
        {
            return true;
        }

        if (HasAttribute(property, RequiredAttributeName))
        {
            return true;
        }

        if (property.Type.IsValueType)
        {
            return property.Type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;
        }

        return property.Type.NullableAnnotation != NullableAnnotation.Annotated;
    }

    internal static bool IsNullable(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated
        || (type.IsValueType
            && type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);

    internal static bool IsNavigation(IPropertySymbol property)
    {
        var type = property.Type;

        if (type.SpecialType == SpecialType.System_String)
        {
            return false;
        }

        // A collection of scalars (for example List<string> or List<Guid>) maps
        // to a primitive collection column, not a navigation.
        if (TryGetEnumerableElementType(type, out var elementType))
        {
            return !IsPrimitiveElement(elementType);
        }

        return type is INamedTypeSymbol { TypeKind: TypeKind.Class };
    }

    private static bool TryGetEnumerableElementType(ITypeSymbol type, out ITypeSymbol elementType)
    {
        if (type is IArrayTypeSymbol array)
        {
            elementType = array.ElementType;
            return true;
        }

        if (type is INamedTypeSymbol named)
        {
            if (named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            {
                elementType = named.TypeArguments[0];
                return true;
            }

            var enumerable = named.AllInterfaces.FirstOrDefault(implemented =>
                implemented.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T);

            if (enumerable is not null)
            {
                elementType = enumerable.TypeArguments[0];
                return true;
            }
        }

        elementType = type;
        return false;
    }

    private static bool IsPrimitiveElement(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String
        || (type.IsValueType
            && type is not INamedTypeSymbol { IsGenericType: true }
            && type.TypeKind != TypeKind.Error);

    /// <summary>
    /// A non-nullable primitive collection column can be omitted from an insert payload and
    /// default to an empty collection. An explicit null still fails validation.
    /// </summary>
    private static bool IsNonEmptyableCollection(IPropertySymbol property) =>
        property.Type.SpecialType != SpecialType.System_String
        && property.Type.NullableAnnotation == NullableAnnotation.NotAnnotated
        && !IsNavigation(property)
        && TryGetEnumerableElementType(property.Type, out var elementType)
        && IsPrimitiveElement(elementType);

    internal static bool HasAttribute(IPropertySymbol property, string attributeName) =>
        property.GetAttributes().Any(attribute => IsAttribute(attribute, attributeName));

    internal static bool IsAttribute(AttributeData attribute, string attributeName) =>
        attribute.AttributeClass?.ToDisplayString() == attributeName;

    internal static bool IsDatabaseGenerated(IPropertySymbol property, int option)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (!IsAttribute(attribute, DatabaseGeneratedAttributeName)
                || attribute.ConstructorArguments.Length == 0)
            {
                continue;
            }

            if (attribute.ConstructorArguments[0].Value is int value && value == option)
            {
                return true;
            }
        }

        return false;
    }

    private static ImmutableArray<AttributeData> GetValidationAttributes(IPropertySymbol property) =>
        property.GetAttributes()
            .Where(IsValidationAttribute)
            .ToImmutableArray();

    private static bool IsValidationAttribute(AttributeData attribute)
    {
        for (var type = attribute.AttributeClass; type is not null; type = type.BaseType)
        {
            if (type.ToDisplayString() == ValidationAttributeName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsValidatableValueObject(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named
            && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
            && named.TypeArguments.Length == 1)
        {
            type = named.TypeArguments[0];
        }

        return type.ToDisplayString() == ValidatableObjectInterfaceName
            || type.AllInterfaces.Any(
                implemented => implemented.ToDisplayString() == ValidatableObjectInterfaceName);
    }

    private static string RenderAttributeUsage(AttributeData attribute, Compilation compilation)
    {
        var arguments = new List<string>();

        foreach (var argument in attribute.ConstructorArguments)
        {
            arguments.Add(RenderTypedConstant(argument, compilation));
        }

        foreach (var namedArgument in attribute.NamedArguments)
        {
            arguments.Add(
                EscapeIdentifier(namedArgument.Key)
                + " = "
                + RenderTypedConstant(namedArgument.Value, compilation));
        }

        return "["
            + attribute.AttributeClass!.ToDisplayString(TypeFormat)
            + "("
            + string.Join(", ", arguments)
            + ")]";
    }

    private static string RenderAttributeCreation(AttributeData attribute, Compilation compilation)
    {
        var constructorArguments = new List<string>();

        foreach (var argument in attribute.ConstructorArguments)
        {
            constructorArguments.Add(RenderTypedConstant(argument, compilation));
        }

        var creation = "new "
            + attribute.AttributeClass!.ToDisplayString(TypeFormat)
            + "("
            + string.Join(", ", constructorArguments)
            + ")";

        if (attribute.NamedArguments.Length == 0)
        {
            return creation;
        }

        var namedArguments = attribute.NamedArguments
            .Select(namedArgument =>
                EscapeIdentifier(namedArgument.Key)
                + " = "
                + RenderTypedConstant(namedArgument.Value, compilation));

        return creation + " { " + string.Join(", ", namedArguments) + " }";
    }

    private static string RenderTypedConstant(TypedConstant constant, Compilation compilation)
    {
        if (constant.IsNull)
        {
            return "null";
        }

        switch (constant.Kind)
        {
            case TypedConstantKind.Array:
                var elementType = constant.Type is IArrayTypeSymbol arrayType
                    ? FormatType(arrayType.ElementType, compilation, makeNullable: false)
                    : "object";
                var elements = constant.Values
                    .Select(value => RenderTypedConstant(value, compilation));

                return "new "
                    + elementType
                    + "[] { "
                    + string.Join(", ", elements)
                    + " }";

            case TypedConstantKind.Type:
                return constant.Value is ITypeSymbol type
                    ? "typeof(" + FormatType(type, compilation, makeNullable: false) + ")"
                    : "typeof(object)";

            case TypedConstantKind.Enum:
                return RenderEnumConstant(constant, compilation);

            case TypedConstantKind.Primitive:
                return SymbolDisplay.FormatPrimitive(
                    constant.Value!,
                    quoteStrings: true,
                    useHexadecimalNumbers: false) ?? "null";

            default:
                return "null";
        }
    }

    private static string RenderEnumConstant(TypedConstant constant, Compilation compilation)
    {
        if (constant.Type is not INamedTypeSymbol enumType)
        {
            return "null";
        }

        foreach (var field in enumType.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.HasConstantValue && Equals(field.ConstantValue, constant.Value))
            {
                return FormatType(enumType, compilation, makeNullable: false)
                    + "."
                    + EscapeIdentifier(field.Name);
            }
        }

        var numericValue = Convert.ToString(constant.Value, CultureInfo.InvariantCulture) ?? "0";
        return "(" + FormatType(enumType, compilation, makeNullable: false) + ")" + numericValue;
    }

    internal static string FormatType(ITypeSymbol type, Compilation compilation, bool makeNullable)
    {
        if (makeNullable)
        {
            if (type.IsValueType
                && type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T)
            {
                if (type is INamedTypeSymbol named)
                {
                    type = compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(named);
                }
                else
                {
                    type = type.WithNullableAnnotation(NullableAnnotation.Annotated);
                }
            }
            else
            {
                type = type.WithNullableAnnotation(NullableAnnotation.Annotated);
            }
        }

        return type.ToDisplayString(TypeFormat);
    }

    private static void AddProperty(
        ImmutableArray<string>.Builder properties,
        IPropertySymbol property,
        string type,
        bool required,
        bool present,
        IEnumerable<string>? attributes = null,
        string? initializer = null)
    {
        var declaration = new StringBuilder();

        if (attributes is not null)
        {
            foreach (var attribute in attributes)
            {
                declaration.Append("    ").AppendLine(attribute);
            }
        }

        declaration.Append("    public ");

        if (required)
        {
            declaration.Append("required ");
        }

        declaration.Append(type)
            .Append(' ')
            .Append(EscapeIdentifier(property.Name))
            .Append(" { get; init; }");

        if (present)
        {
            declaration.Append(" = new global::Common.Absent();");
        }
        else if (initializer is not null)
        {
            declaration.Append(" = ").Append(initializer).Append(';');
        }

        properties.Add(declaration.ToString());
    }

    private static void AddValidation(
        ImmutableArray<string>.Builder validations,
        IPropertySymbol property,
        Compilation compilation,
        string[] attributeCreations,
        bool validateValueObject)
    {
        if (attributeCreations.Length > 0 || validateValueObject)
        {
            var name = EscapeIdentifier(property.Name);
            validations.Add(
                "        foreach (var result in global::Common.Validation.PresentValidation.Validate("
                + name
                + ", nameof("
                + name
                + "), new global::System.ComponentModel.DataAnnotations.ValidationAttribute[] { "
                + string.Join(", ", attributeCreations)
                + " })) { yield return result; }");
        }

        // Reference-type nullability is erased at runtime, so the JSON converter cannot
        // reject null for a non-nullable reference type; validate it here instead.
        if (property.Type.IsValueType
            || IsNullable(property.Type)
            || HasAttribute(property, RequiredAttributeName))
        {
            return;
        }

        var propertyName = EscapeIdentifier(property.Name);
        validations.Add(
            "        if ("
            + propertyName
            + ".Value is global::Common.Value<"
            + FormatType(property.Type, compilation, makeNullable: false)
            + "> "
            + propertyName
            + "Value && "
            + propertyName
            + "Value.Content is null) { yield return new global::System.ComponentModel.DataAnnotations.ValidationResult("
            + SymbolDisplay.FormatLiteral("The " + property.Name + " field is required.", quote: true)
            + ", new[] { nameof("
            + propertyName
            + ") }); }");
    }

    private static void AddValueObjectValidation(
        ImmutableArray<string>.Builder validations,
        IPropertySymbol property)
    {
        var name = EscapeIdentifier(property.Name);
        validations.Add(
            "        foreach (var result in global::Common.Validation.ValueObjectValidation.Validate("
            + name
            + ", nameof("
            + name
            + "))) { yield return result; }");
    }

    /// <summary>
    /// Insert contracts carry values directly rather than through <c>Present&lt;T&gt;</c>, so a
    /// non-nullable reference member needs an explicit null check: nullability is erased at
    /// runtime and <c>required</c> only rejects a missing member.
    /// </summary>
    private static void AddInsertRequiredValidation(
        ImmutableArray<string>.Builder validations,
        IPropertySymbol property,
        bool isPatch)
    {
        if (!isPatch)
        {
            AddRequiredValidation(validations, property);
        }
    }

    private static void AddRequiredValidation(
        ImmutableArray<string>.Builder validations,
        IPropertySymbol property)
    {
        if (property.Type.IsValueType
            || property.Type.NullableAnnotation != NullableAnnotation.NotAnnotated
            || !IsRequiredForInsert(property)
            || HasAttribute(property, RequiredAttributeName))
        {
            return;
        }

        var name = EscapeIdentifier(property.Name);
        validations.Add(
            "        if ("
            + name
            + " is null) { yield return new global::System.ComponentModel.DataAnnotations.ValidationResult("
            + SymbolDisplay.FormatLiteral("The " + property.Name + " field is required.", quote: true)
            + ", new[] { nameof("
            + name
            + ") }); }");
    }

    internal static string EscapeIdentifier(string name) =>
        SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    internal static string SanitizeHintName(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_'
                ? character
                : '_');
        }

        return builder.Append(".g.cs").ToString();
    }

    private sealed record EntityModel(
        string? Namespace,
        string GeneratedTypeName,
        string HintName,
        ImmutableArray<string> Properties,
        ImmutableArray<string> Validations,
        ImmutableArray<Diagnostic> Diagnostics);
}
