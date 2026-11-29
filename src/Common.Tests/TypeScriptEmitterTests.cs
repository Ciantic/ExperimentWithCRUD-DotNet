using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Common.Query;
using Common.Serialization;
using Common.TypeScript;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Common.Tests;

public sealed class TypeScriptEmitterTests
{
    [Fact]
    public void EmitsITypeScriptTypeAndIGuidIdWithBrandImport()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(SampleContract)]);

        Assert.Contains("import type { Brand } from \"../primitives/Brand.ts\";", output, StringComparison.Ordinal);
        Assert.Contains("export type SampleId = string & Brand<\"SampleId\">;", output, StringComparison.Ordinal);
        Assert.Contains("export const SampleIdSchema = z.uuid().brand<\"SampleId\">();", output, StringComparison.Ordinal);
        Assert.Contains("export type SampleValue = string & Brand<\"SampleValue\">;", output, StringComparison.Ordinal);
        Assert.Contains("export const SampleValueSchema = z.string().min(1).brand<\"SampleValue\">();", output, StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsPresentAndValidationAttributesBeforeNullableAndExactOptional()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(SampleContract)]);

        Assert.Contains("id: SampleId;", output, StringComparison.Ordinal);
        Assert.Contains("requiredValue: SampleValue;", output, StringComparison.Ordinal);
        Assert.Contains("optionalText?: string;", output, StringComparison.Ordinal);
        Assert.Contains("optionalText: z.exactOptional(z.string()),", output, StringComparison.Ordinal);
        Assert.Contains("nullableCode?: string | null;", output, StringComparison.Ordinal);
        Assert.Contains(
            "nullableCode: z.exactOptional(z.string().regex(new RegExp(\"^(?:^[A-Z]\\u002B$)$\")).nullable()),",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsLazyForRecursiveProperties()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(RecursiveNode)]);

        Assert.Contains("children?: RecursiveNode[] | null;", output, StringComparison.Ordinal);
        Assert.Contains(
            "children: z.exactOptional(z.lazy(() => z.array(RecursiveNodeSchema)).nullable()),",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsLazyForIndirectlyRecursiveProperties()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(RecursiveParent)]);

        Assert.Contains(
            "parent: z.exactOptional(z.lazy(() => RecursiveParentSchema).nullable()),",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsTransformedOutputTypesSuchAsBigInt()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(BigIntContract)]);

        Assert.Contains("export type BigCounter = bigint;", output, StringComparison.Ordinal);
        Assert.Contains("export const BigCounterSchema = z.string().regex(/^\\d+$/).transform((s) => BigInt(s));", output, StringComparison.Ordinal);
        Assert.Contains("export const BigIntContractSchema: z.ZodType<BigIntContract, unknown> = z.object({", output, StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsJsonRequirednessForRequestTypes()
    {
        var api = new ApiDescription
        {
            ActionDescriptor = new ActionDescriptor(),
            HttpMethod = "POST",
            RelativePath = "api/test",
        };
        api.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = "request",
            Source = BindingSource.Body,
            Type = typeof(SampleRequest),
        });
        api.SupportedResponseTypes.Add(new ApiResponseType
        {
            StatusCode = 200,
            Type = typeof(SampleResponse),
        });

        var output = new TypeScriptEmitter().Emit(CreateApiDescriptions(api));

        Assert.Contains("name: string;", output, StringComparison.Ordinal);
        Assert.Contains("requiredNullable: string | null;", output, StringComparison.Ordinal);
        Assert.Contains("rememberMe?: boolean;", output, StringComparison.Ordinal);
        Assert.Contains("ready: boolean;", output, StringComparison.Ordinal);
        Assert.Contains("note?: string | null;", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ResponseRequirednessFollowsIgnoreConditionNotRequiredKeyword()
    {
        // CommonJsonOptions.Default omits nulls when writing, so even a `required` nullable
        // response member can be absent.
        var output = new TypeScriptEmitter().Emit([typeof(SampleResponse)]);

        Assert.Contains("ready: boolean;", output, StringComparison.Ordinal);
        Assert.Contains("requiredNote?: string | null;", output, StringComparison.Ordinal);
        Assert.Contains("requiredNote: z.exactOptional(z.string().nullable()),", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ResponseNullablesAreOptionalWithAppliedCommonOptions()
    {
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        CommonJsonOptions.ApplyTo(options);

        var output = new TypeScriptEmitter(options).Emit([typeof(SampleResponse)]);

        Assert.Contains("note?: string | null;", output, StringComparison.Ordinal);
        Assert.Contains("requiredNote?: string | null;", output, StringComparison.Ordinal);
        Assert.Contains("requiredNote: z.exactOptional(z.string().nullable()),", output, StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsExtensionDataAsTopLevelCatchAll()
    {
        var output = new TypeScriptEmitter().Emit([typeof(ExtensionDataContract)]);

        Assert.DoesNotContain("extensions:", output, StringComparison.Ordinal);
        Assert.DoesNotContain("ignored:", output, StringComparison.Ordinal);
        Assert.Contains("[key: string]: unknown;", output, StringComparison.Ordinal);
        Assert.Contains(
            "}).catchall(z.unknown());",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectionQueryOperationsInferOnlySelectAndInclude()
    {
        var api = new ApiDescription
        {
            ActionDescriptor = new ActionDescriptor(),
            HttpMethod = "GET",
            RelativePath = "api/widgets",
        };
        api.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = "query",
            Source = BindingSource.Body,
            Type = typeof(WidgetQuery),
            BindingInfo = new BindingInfo { BinderType = typeof(QueryPayloadModelBinder<WidgetQuery>) },
        });
        api.SupportedResponseTypes.Add(new ApiResponseType
        {
            StatusCode = 200,
            Type = typeof(List<WidgetProjection>),
        });

        var output = new TypeScriptEmitter().EmitOperations(CreateApiDescriptions(api));

        // The concrete query type stays in the parameter so excess property checks apply;
        // only select/include are inferred, because only they narrow the response.
        Assert.Contains(
            "export function operation"
            + "<const TSelect extends WidgetQuery[\"select\"] = undefined, "
            + "const TInclude extends WidgetQuery[\"include\"] = undefined>"
            + "(query?: WidgetQuery & { select?: TSelect; include?: TInclude }, options?: { readonly id?: string })"
            + ": HttpOperation<WidgetSelected<QueryShape<TSelect, TInclude>>[], never> {",
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            "import { buildProjectionSchema, encodeQueryString, type HttpOperation, type QueryShape } from \"../operations.ts\";",
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            "responseSchema: z.array(buildProjectionSchema<WidgetSelected<QueryShape<TSelect, TInclude>>>(WidgetFieldSchemas, query)),",
            output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("as unknown as", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectionQueryWithoutIncludeInfersOnlySelect()
    {
        var api = new ApiDescription
        {
            ActionDescriptor = new ActionDescriptor(),
            HttpMethod = "GET",
            RelativePath = "api/gadgets",
        };
        api.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = "query",
            Source = BindingSource.Body,
            Type = typeof(GadgetQuery),
            BindingInfo = new BindingInfo { BinderType = typeof(QueryPayloadModelBinder<GadgetQuery>) },
        });
        api.SupportedResponseTypes.Add(new ApiResponseType
        {
            StatusCode = 200,
            Type = typeof(List<GadgetProjection>),
        });

        var output = new TypeScriptEmitter().EmitOperations(CreateApiDescriptions(api));

        Assert.Contains(
            "export function operation"
            + "<const TSelect extends GadgetQuery[\"select\"] = undefined>"
            + "(query?: GadgetQuery & { select?: TSelect }, options?: { readonly id?: string })"
            + ": HttpOperation<GadgetSelected<QueryShape<TSelect>>[], never> {",
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            "import { buildProjectionSchema, encodeQueryString, type HttpOperation, type QueryShape } from \"../operations.ts\";",
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            "responseSchema: z.array(buildProjectionSchema<GadgetSelected<QueryShape<TSelect>>>(GadgetFieldSchemas, query)),",
            output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("as unknown as", output, StringComparison.Ordinal);
    }

    [Fact]
    public void OperationsRejectRouteParameters()
    {
        var api = new ApiDescription
        {
            ActionDescriptor = new ActionDescriptor(),
            HttpMethod = "GET",
            RelativePath = "api/items/{id}",
        };
        api.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = "id",
            Source = BindingSource.Path,
            Type = typeof(Guid),
        });

        var exception = Assert.Throws<NotSupportedException>(
            () => new TypeScriptEmitter().EmitOperations(CreateApiDescriptions(api)));

        Assert.Contains("parameter 'id'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OperationsRejectPlainQueryParameters()
    {
        var api = new ApiDescription
        {
            ActionDescriptor = new ActionDescriptor(),
            HttpMethod = "GET",
            RelativePath = "api/items",
        };
        api.ParameterDescriptions.Add(new ApiParameterDescription
        {
            Name = "page",
            Source = BindingSource.Query,
            Type = typeof(int),
        });

        var exception = Assert.Throws<NotSupportedException>(
            () => new TypeScriptEmitter().EmitOperations(CreateApiDescriptions(api)));

        Assert.Contains("parameter 'page'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EmitCallsDoNotReuseRegisteredTypes()
    {
        var emitter = new TypeScriptEmitter();
        emitter.Emit([typeof(SampleContract)]);

        var output = emitter.Emit([typeof(BigIntContract)]);

        Assert.DoesNotContain("SampleContract", output, StringComparison.Ordinal);
        Assert.Contains("BigIntContract", output, StringComparison.Ordinal);
    }

    [Fact]
    public void EmitsFlatQueryFiltersWithShorthandsBetweenTupleAndNoPrefixCollisions()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(OrderFilter)]);

        Assert.Contains("and?: OrderFilter[];", output, StringComparison.Ordinal);
        Assert.Contains("or?: OrderFilter[];", output, StringComparison.Ordinal);

        // Eq + Any -> bare shorthand (no __eq) + explicit non-eq ops
        Assert.Contains("  id?: SampleId;", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  id__eq", output, StringComparison.Ordinal);
        Assert.Contains("  id__any?: SampleId[];", output, StringComparison.Ordinal);
        Assert.Contains("  id: z.exactOptional(SampleIdSchema),", output, StringComparison.Ordinal);
        Assert.Contains("  id__any: z.exactOptional(z.array(SampleIdSchema)),", output, StringComparison.Ordinal);

        // Eq + IsNull -> nullable bare shorthand (no __eq) + explicit __isNull
        Assert.Contains("  number?: string | null;", output, StringComparison.Ordinal);
        Assert.DoesNotContain("  number__eq", output, StringComparison.Ordinal);
        Assert.Contains("  number__isNull?: boolean;", output, StringComparison.Ordinal);
        Assert.Contains("  number: z.exactOptional(z.string().nullable()),", output, StringComparison.Ordinal);

        // IsNull only -> bare null shorthand + explicit __isNull
        Assert.Contains("  deletedAt?: null;", output, StringComparison.Ordinal);
        Assert.Contains("  deletedAt__isNull?: boolean;", output, StringComparison.Ordinal);
        Assert.Contains("  deletedAt: z.exactOptional(z.null()),", output, StringComparison.Ordinal);

        // Between + Gt (no Eq/IsNull) -> no bare key, tuple for between
        Assert.DoesNotContain("  amount?:", output, StringComparison.Ordinal);
        Assert.Contains("  amount__gt?: number;", output, StringComparison.Ordinal);
        Assert.Contains("  amount__between?: [number, number];", output, StringComparison.Ordinal);
        Assert.Contains("  amount__between: z.exactOptional(z.tuple([z.number(), z.number()])),", output, StringComparison.Ordinal);

        // Sibling entity with shared prefix (OrderRow*) must not leak into OrderFilter
        Assert.DoesNotContain("rowId", output, StringComparison.Ordinal);
    }

    public readonly record struct BigCounter(long Value) : ITypeScriptType
    {
        public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
        {
            Name = nameof(BigCounter),
            TypeScriptType = "bigint",
            ZodSchema = "z.string().regex(/^\\d+$/).transform((s) => BigInt(s))",
        };
    }

    public sealed record BigIntContract
    {
        public required BigCounter Count { get; init; }
    }

    public readonly record struct SampleId(Guid Value) : IGuidId<SampleId>
    {
        public static SampleId From(Guid value) => new(value);
    }

    public readonly record struct SampleValue(string Value) : ITypeScriptType
    {
        public static TypeScriptTypeDefinition TypeScriptDefinition { get; } = new()
        {
            Name = nameof(SampleValue),
            TypeScriptType = "string & Brand<\"SampleValue\">",
            ZodSchema = "z.string().min(1).brand<\"SampleValue\">()",
            UsesBrand = true,
        };
    }

    public sealed record SampleContract
    {
        public required SampleId Id { get; init; }

        public required SampleValue RequiredValue { get; init; }

        public Present<string> OptionalText { get; init; } = new Absent();

        [RegularExpression("^[A-Z]+$")]
        public Present<string?> NullableCode { get; init; } = new Absent();
    }

    public sealed record RecursiveNode
    {
        public required string Name { get; init; }

        public IReadOnlyList<RecursiveNode>? Children { get; init; }
    }

    public sealed record RecursiveParent
    {
        public required string Name { get; init; }

        public RecursiveChild? Child { get; init; }
    }

    public sealed record RecursiveChild
    {
        public RecursiveParent? Parent { get; init; }
    }

    public sealed record SampleRequest
    {
        public required string Name { get; init; }

        public required string? RequiredNullable { get; init; }

        public bool RememberMe { get; init; }
    }

    public sealed record SampleResponse
    {
        public bool Ready { get; init; }

        public string? Note { get; init; }

        public required string? RequiredNote { get; init; }
    }

    public sealed record ExtensionDataContract
    {
        public required string Name { get; init; }

        [JsonExtensionData]
        public Dictionary<string, object?> Extensions { get; init; } = [];

        [JsonIgnore]
        public string Ignored { get; init; } = "ignored";
    }

    public sealed record WidgetQuery
    {
        public IReadOnlyList<string>? Select { get; init; }

        public WidgetInclude? Include { get; init; }

        public string? Filters { get; init; }
    }

    public sealed record WidgetInclude
    {
        public WidgetQuery? Rows { get; init; }
    }

    public sealed record WidgetProjection
    {
        public Guid Id { get; init; }

        public string? Name { get; init; }
    }

    public sealed record GadgetQuery
    {
        public IReadOnlyList<string>? Select { get; init; }

        public string? Filters { get; init; }
    }

    public sealed record GadgetProjection
    {
        public Guid Id { get; init; }
    }

    public union OrderIdOp(Eq<SampleId>, Any<SampleId>);
    public sealed record OrderIdFilter(OrderIdOp Op);

    public union OrderNumberOp(Eq<string>, IsNull);
    public sealed record OrderNumberFilter(OrderNumberOp Op);

    public sealed record OrderDeletedAtFilter(IsNull Op);

    public union OrderAmountOp(Gt<decimal>, Between<decimal>);
    public sealed record OrderAmountFilter(OrderAmountOp Op);

    // Sibling entity filter sharing the "Order" prefix to guard against prefix collisions.
    public sealed record OrderRowIdFilter(Eq<SampleId> Op);

    [JsonConverter(typeof(OrderFilterJsonConverter))]
    public union OrderFilter(
        And<OrderFilter>,
        Or<OrderFilter>,
        OrderIdFilter,
        OrderNumberFilter,
        OrderDeletedAtFilter,
        OrderAmountFilter);

    public sealed class OrderFilterJsonConverter : JsonConverter<OrderFilter>
    {
        public override OrderFilter Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(System.Text.Json.Utf8JsonWriter writer, OrderFilter value, System.Text.Json.JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }

    private static TestApiDescriptionProvider CreateApiDescriptions(
        params ApiDescription[] descriptions) =>
        new TestApiDescriptionProvider(
            new ApiDescriptionGroupCollection(
                [new ApiDescriptionGroup("tests", descriptions)],
                1));

    private sealed class TestApiDescriptionProvider(ApiDescriptionGroupCollection groups)
        : IApiDescriptionGroupCollectionProvider
    {
        public ApiDescriptionGroupCollection ApiDescriptionGroups { get; } = groups;
    }
}
