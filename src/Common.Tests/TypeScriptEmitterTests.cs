using System.ComponentModel.DataAnnotations;
using Common.Serialization;
using Common.TypeScript;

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
            "nullableCode: z.exactOptional(z.string().regex(new RegExp(\"^[A-Z]\\u002B$\")).nullable()),",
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
    public void EmitsTransformedOutputTypesSuchAsBigInt()
    {
        var emitter = new TypeScriptEmitter();
        var output = emitter.Emit([typeof(BigIntContract)]);

        Assert.Contains("export type BigCounter = bigint;", output, StringComparison.Ordinal);
        Assert.Contains("export const BigCounterSchema = z.string().regex(/^\\d+$/).transform((s) => BigInt(s));", output, StringComparison.Ordinal);
        Assert.Contains("export const BigIntContractSchema: z.ZodType<BigIntContract, unknown> = z.object({", output, StringComparison.Ordinal);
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
}
