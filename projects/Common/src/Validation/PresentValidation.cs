using System.ComponentModel.DataAnnotations;

namespace Common.Validation;

/// <summary>Validates the value inside a <see cref="Present{T}"/> only when it is supplied.</summary>
public static class PresentValidation
{
    public static IEnumerable<ValidationResult> Validate<T>(
        Present<T> value,
        string memberName,
        IEnumerable<ValidationAttribute> attributes)
    {
        if (value.Value is Absent or null)
        {
            yield break;
        }

        object? suppliedValue = value.Value is Set<T> set ? set.Value : null;
        var instance = suppliedValue ?? new object();
        var context = new ValidationContext(instance)
        {
            MemberName = memberName,
            DisplayName = memberName,
        };

        var results = new List<ValidationResult>();
        Validator.TryValidateValue(suppliedValue!, context, results, attributes);

        if (suppliedValue is IValidatableObject validatableValue)
        {
            var nestedResults = new List<ValidationResult>();
            Validator.TryValidateObject(
                validatableValue,
                new ValidationContext(validatableValue),
                nestedResults,
                validateAllProperties: true);

            foreach (var result in nestedResults)
            {
                results.Add(new ValidationResult(result.ErrorMessage, [memberName]));
            }
        }

        foreach (var result in results)
        {
            yield return result;
        }
    }
}
