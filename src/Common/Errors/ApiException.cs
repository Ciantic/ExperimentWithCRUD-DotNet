namespace Common.Errors;

/// <summary>
/// Base exception for domain/endpoint errors that map to structured HTTP responses
/// and typed TypeScript <c>ApiError</c> subclasses. The HTTP status and error code
/// come from the subclass's <see cref="ApiErrorAttribute"/>, the single source shared
/// with the TypeScript emitter.
/// </summary>
public abstract class ApiException : Exception
{
    protected ApiException(string message)
        : base(message)
    {
        var metadata = ApiErrorAttribute.Get(GetType());
        StatusCode = metadata.StatusCode;
        Code = metadata.Code;
    }

    public int StatusCode { get; }

    public string Code { get; }
}

/// <summary>
/// Supplies the HTTP status and stable API error code for an <see cref="ApiException"/>
/// subclass. Required on every concrete subclass.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ApiErrorAttribute(int statusCode, string code) : Attribute
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;

    /// <summary>Reads the attribute from <paramref name="exceptionType"/> or throws if it is missing.</summary>
    public static ApiErrorAttribute Get(Type exceptionType)
    {
        ArgumentNullException.ThrowIfNull(exceptionType);

        return exceptionType.GetCustomAttributes(typeof(ApiErrorAttribute), inherit: false)
                .FirstOrDefault() as ApiErrorAttribute
            ?? throw new InvalidOperationException(
                $"ApiException '{exceptionType.FullName}' must have [ApiError(statusCode, code)].");
    }
}

/// <summary>
/// Non-generic metadata contract implemented by <see cref="ThrowsAttribute{TException}"/>.
/// </summary>
public interface IThrowsMetadata
{
    Type ExceptionType { get; }
}

/// <summary>
/// Declares that a controller action can throw <typeparamref name="TException"/>,
/// allowing the TypeScript SDK emitter to generate typed error classes and unions.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ThrowsAttribute<TException> : Attribute, IThrowsMetadata
    where TException : ApiException
{
    public Type ExceptionType => typeof(TException);
}
