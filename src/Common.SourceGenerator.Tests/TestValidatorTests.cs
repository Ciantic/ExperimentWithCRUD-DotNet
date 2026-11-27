using Common;
using System.ComponentModel.DataAnnotations;

namespace Common.SourceGenerator.Tests;

public sealed class TestValidatorTests
{
    [Fact]
    public void InsertValidatesNestedValueObjects()
    {
        var valid = new ValidatedEntityInsert
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Email = TestEmail.From("person@example.com"),
        };
        Assert.Empty(Validate(valid));

        var invalid = new ValidatedEntityInsert
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Email = TestEmail.From("not-an-email"),
        };

        var results = Validate(invalid);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(ValidatedEntityInsert.Email)));
    }

    [Fact]
    public void PatchValidatesNestedValueObjects()
    {
        var invalid = new ValidatedEntityPatch
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Version = 0,
            Email = new Value<TestEmail?>(TestEmail.From("not-an-email")),
        };

        var results = Validate(invalid);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(ValidatedEntityPatch.Email)));
    }

    [Fact]
    public void InsertRejectsNullForNonNullableReferenceProperties()
    {
        var insert = new NonNullableInsertEntityInsert
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Name = null!,
        };

        var results = Validate(insert);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(NonNullableInsertEntityInsert.Name)));
    }

    [Fact]
    public void PatchRejectsNullForNonNullableReferenceProperties()    {
        var patch = new NonNullablePatchEntityPatch
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Version = 0,
            Name = new Value<string>(null!),
        };

        var results = Validate(patch);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(NonNullablePatchEntityPatch.Name)));
    }

    private static List<ValidationResult> Validate<T>(T value)
        where T : IValidatableObject
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            value,
            new ValidationContext(value),
            results,
            validateAllProperties: true);
        return results;
    }
}
