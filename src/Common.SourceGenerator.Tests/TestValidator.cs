using Common.Attributes;
using System.ComponentModel.DataAnnotations;

namespace Common.SourceGenerator.Tests;

[DbPatchable]
[DbInsertable]
public sealed record ValidatedEntity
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

    public TestEmail? Email { get; init; }
}

[DbPatchable]
public sealed record NonNullablePatchEntity
{
    [Key]
    public required Guid Id { get; init; }

    [DbTenant]
    public required Guid TenantId { get; init; }

    [DbVersion]
    public long Version { get; init; }

    public required string Name { get; init; }
}

[DbInsertable]
public sealed record NonNullableInsertEntity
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

    public required string Name { get; init; }
}

public readonly record struct TestEmail(string Value) : IValidatableObject
{
    private static readonly EmailAddressAttribute Validator = new();

    public static TestEmail From(string value) => new(value.Trim());

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Validator.IsValid(Value))
        {
            yield return new ValidationResult(
                "The email address is not valid.",
                [nameof(Value)]);
        }
    }
}
