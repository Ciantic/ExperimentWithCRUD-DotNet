namespace Common.Errors;

/// <summary>
/// Base exception for domain/endpoint errors that map to structured HTTP responses
/// and typed TypeScript <c>ApiError</c> subclasses.
/// </summary>
public abstract class ApiException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;
}

/// <summary>
/// Supplies the HTTP status and stable API error code for an <see cref="ApiException"/>
/// so generators do not need to instantiate the exception.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ApiErrorAttribute(int statusCode, string code) : Attribute
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;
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
