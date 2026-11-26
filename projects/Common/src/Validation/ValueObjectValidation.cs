using System.ComponentModel.DataAnnotations;

namespace Common.Validation;

/// <summary>Validates a nested value object and maps its errors to the parent member.</summary>
public static class ValueObjectValidation
{
    public static IEnumerable<ValidationResult> Validate(object? value, string memberName)
    {
        if (value is not IValidatableObject validatableValue)
        {
            yield break;
        }

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(
            validatableValue,
            new ValidationContext(validatableValue),
            results,
            validateAllProperties: true);

        foreach (var result in results)
        {
            yield return new ValidationResult(result.ErrorMessage, [memberName]);
        }
    }
}
