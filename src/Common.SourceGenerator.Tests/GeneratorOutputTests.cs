using Common.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Runtime.InteropServices;

namespace Common.SourceGenerator.Tests;

public sealed class GeneratorOutputTests
{
    private const string Source = """
        #nullable enable
        using Common.Attributes;
        using System;
        using System.ComponentModel.DataAnnotations;

        namespace Sample;

        [DbPatchable]
        [DbInsertable]
        [DbQueryable]
        [PatchableEndpoint(typeof(SampleDbContext), "api/samples")]
        [InsertableEndpoint(typeof(SampleDbContext), "api/samples")]
        [QueryableEndpoint(typeof(SampleDbContext), "api/samples")]
        public sealed record Sample
        {
            [Key]
            public required Guid Id { get; init; }

            [DbTenant]
            public required Guid TenantId { get; init; }

            [DbVersion]
            public long Version { get; init; }

            [DbCreatedAt]
            public required DateTimeOffset CreatedAt { get; init; }

            [DbUpdatedAt]
            public required DateTimeOffset UpdatedAt { get; init; }

            public string? Name { get; init; }
        }

        public sealed class SampleDbContext
        {
        }
        """;

    [Fact]
    public void GeneratesPatchControllerWithConditionalSetters()
    {
        var result = RunGenerators();
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed class SamplePatchController", generated, StringComparison.Ordinal);
        Assert.Contains("[Route(\"api/samples\")]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType(StatusCodes.Status204NoContent)]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]", generated, StringComparison.Ordinal);
        Assert.Contains(
            "[TenantPermission(\"sample:patch\", TenantProperty = \"TenantId\")]",
            generated,
            StringComparison.Ordinal);
        Assert.Contains("[Authorize]", generated, StringComparison.Ordinal);
        Assert.Contains(
            "SetIfPresent(setters, invoice => invoice.Name, patch.Name);",
            generated,
            StringComparison.Ordinal);
        Assert.Contains("ExecuteUpdateAsync", generated, StringComparison.Ordinal);
        Assert.Contains("invoice.Version + 1", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "SetIfPresent(setters, invoice => invoice.CreatedAt",
            generated,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "SetIfPresent(setters, invoice => invoice.UpdatedAt",
            generated,
            StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratesInsertControllerThatMapsAndSavesContracts()
    {
        var result = RunGenerators();
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed class SampleInsertController", generated, StringComparison.Ordinal);
        Assert.Contains("[HttpPost]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<global::System.Guid[]>(StatusCodes.Status201Created)]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]", generated, StringComparison.Ordinal);
        Assert.Contains("[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]", generated, StringComparison.Ordinal);
        Assert.Contains(
            "[TenantPermission(\"sample:insert\", TenantProperty = \"TenantId\")]",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "dbContext.Set<global::Sample.Sample>().AddRange(entities);",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "await dbContext.SaveChangesAsync(cancellationToken);",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "CreatedAt = insert.CreatedAt ?? global::System.DateTimeOffset.UtcNow,",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "UpdatedAt = insert.UpdatedAt ?? global::System.DateTimeOffset.UtcNow,",
            generated,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Version = insert.Version", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratesQueryControllerWithResponseMetadata()
    {
        var result = RunGenerators();
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed partial class SampleQueryController", generated, StringComparison.Ordinal);
        Assert.Contains("[HttpGet]", generated, StringComparison.Ordinal);
        Assert.Contains(
            "[ProducesResponseType<IReadOnlyList<global::Sample.SampleProjection>>(StatusCodes.Status200OK)]",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]",
            generated,
            StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratesPatchContractForTheSameEntity()
    {
        var result = RunGenerators();
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed partial record SamplePatch", generated, StringComparison.Ordinal);
        Assert.Contains(
            "public global::Common.Present<string?> Name",
            generated,
            StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratesInsertContractForTheSameEntity()
    {
        var result = RunGenerators();
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed partial record SampleInsert", generated, StringComparison.Ordinal);
        Assert.Contains(
            "public global::System.DateTimeOffset? CreatedAt",
            generated,
            StringComparison.Ordinal);
    }

    [Fact]
    public void InsertContractIncludesPrimitiveCollections()
    {
        const string Source = """
            #nullable enable
            using Common.Attributes;
            using System;
            using System.Collections.Generic;
            using System.ComponentModel.DataAnnotations;

            namespace Sample;

            [DbInsertable]
            public sealed record Taggable
            {
                [Key]
                public required Guid Id { get; init; }

                public List<string> Tags { get; init; } = [];

                public List<Child> Children { get; init; } = [];
            }

            public sealed record Child
            {
                public required Guid Id { get; init; }
            }
            """;

        var result = RunGenerators(Source);
        var generated = string.Join(
            Environment.NewLine,
            result.Results.SelectMany(runResult => runResult.GeneratedSources)
                .Select(source => source.SourceText.ToString()));

        Assert.Contains("public sealed partial record TaggableInsert", generated, StringComparison.Ordinal);
        // A collection of scalars is a primitive collection column, not a navigation. It is
        // optional because it defaults to an empty collection.
        Assert.Contains(
            "public global::System.Collections.Generic.List<string> Tags { get; init; } = [];",
            generated,
            StringComparison.Ordinal);
        // A collection of entities is still a navigation and stays off the contract.
        Assert.DoesNotContain("Children", generated, StringComparison.Ordinal);
    }

    private static GeneratorDriverRunResult RunGenerators(string? source = null)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var syntaxTree = CSharpSyntaxTree.ParseText(source ?? Source, parseOptions);

        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Attribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location),
            MetadataReference.CreateFromFile(
                Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.Runtime.dll")),
            MetadataReference.CreateFromFile(typeof(DbPatchableAttribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(KeyAttribute).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(DatabaseGeneratedAttribute).Assembly.Location),
        };

        var compilation = CSharpCompilation.Create(
            "GeneratorOutputTest",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(
            [
                new DbContractGenerator().AsSourceGenerator(),
                new DbQueryGenerator().AsSourceGenerator(),
                new PatchEndpointGenerator().AsSourceGenerator(),
                new InsertEndpointGenerator().AsSourceGenerator(),
                new QueryEndpointGenerator().AsSourceGenerator(),
            ],
            parseOptions: parseOptions);

        driver = (CSharpGeneratorDriver)driver.RunGenerators(compilation);

        return driver.GetRunResult();
    }
}
