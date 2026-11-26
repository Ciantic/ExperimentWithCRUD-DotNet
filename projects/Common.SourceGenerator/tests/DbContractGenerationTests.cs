using Common;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Common.SourceGenerator.Tests;

public sealed class DbContractGenerationTests
{
    [Fact]
    public void PatchContainsTargetAndPresentFields()
    {
        Assert.Equal(typeof(Guid), typeof(TestEntityPatch).GetProperty(nameof(TestEntityPatch.Id))!.PropertyType);
        Assert.Equal(typeof(Guid), typeof(TestEntityPatch).GetProperty(nameof(TestEntityPatch.TenantId))!.PropertyType);
        Assert.Equal(typeof(long), typeof(TestEntityPatch).GetProperty(nameof(TestEntityPatch.Version))!.PropertyType);
        Assert.Equal(typeof(Present<string?>), typeof(TestEntityPatch).GetProperty(nameof(TestEntityPatch.Name))!.PropertyType);
        Assert.Equal(typeof(Present<int?>), typeof(TestEntityPatch).GetProperty(nameof(TestEntityPatch.Quantity))!.PropertyType);
        Assert.Null(typeof(TestEntityPatch).GetProperty(nameof(TestEntity.CreatedAt)));
        Assert.Null(typeof(TestEntityPatch).GetProperty(nameof(TestEntity.UpdatedAt)));
    }

    [Fact]
    public void InsertOmitsManagedFields()
    {
        Assert.Equal(typeof(Guid), typeof(TestEntityInsert).GetProperty(nameof(TestEntityInsert.Id))!.PropertyType);
        Assert.Equal(
            typeof(DateTimeOffset?),
            typeof(TestEntityInsert).GetProperty(nameof(TestEntityInsert.CreatedAt))!.PropertyType);
        Assert.Null(typeof(TestEntityInsert).GetProperty(nameof(TestEntity.Version)));
    }

    [Fact]
    public void InsertCopiesEntityValidationAttributes()
    {
        var attribute = typeof(TestEntityInsert)
            .GetProperty(nameof(TestEntityInsert.Name))!
            .GetCustomAttribute<RegularExpressionAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal("^[A-Za-z0-9]+$", attribute.Pattern);
    }

    [Fact]
    public void InsertValidatesCopiedAttributes()
    {
        var valid = new TestEntityInsert
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Name = "ABC123",
        };
        Assert.Empty(Validate(valid));

        var invalid = new TestEntityInsert
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Name = "ABC 123",
        };

        var results = Validate(invalid);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(TestEntityInsert.Name)));
    }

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
            Email = new Set<TestEmail?>(TestEmail.From("not-an-email")),
        };

        var results = Validate(invalid);
        Assert.Contains(
            results,
            result => result.MemberNames.Contains(nameof(ValidatedEntityPatch.Email)));
    }

    [Fact]
    public void PatchValidatesOnlySuppliedValues()
    {
        var invalidResults = Validate(CreatePatch("ABC 123"));
        Assert.Contains(
            invalidResults,
            result => result.MemberNames.Contains(nameof(TestEntityPatch.Name)));

        Assert.Empty(Validate(CreatePatch("ABC123")));

        var absent = new TestEntityPatch
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            Version = 0,
        };
        Assert.Empty(Validate(absent));
    }

    private static TestEntityPatch CreatePatch(string name) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Version = 0,
        Name = new Set<string?>(name),
    };

    private static List<ValidationResult> Validate<T>(T patch)
        where T : IValidatableObject
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            patch,
            new ValidationContext(patch),
            results,
            validateAllProperties: true);
        return results;
    }
}
