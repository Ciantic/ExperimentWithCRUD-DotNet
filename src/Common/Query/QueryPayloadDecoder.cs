using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using Common.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Common.Query;

/// <summary>
/// Decodes the <c>?q=</c> query string parameter into a query contract.
/// Accepts either raw JSON (starting with <c>{</c>) or Base64 / Base64Url
/// encoded UTF-8 JSON. An empty or omitted parameter decodes as <c>{}</c>.
/// </summary>
public static class QueryPayloadDecoder
{
    public static TQuery Decode<TQuery>(string? raw, JsonSerializerOptions? options = null)
        where TQuery : new()
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new TQuery();
        }

        var trimmed = raw.Trim();
        var jsonOptions = options ?? CommonJsonOptions.Default;

        string json;
        if (trimmed.StartsWith('{'))
        {
            json = trimmed;
        }
        else
        {
            json = DecodeBase64Json(trimmed);
        }

        var result = JsonSerializer.Deserialize<TQuery>(json, jsonOptions);
        return result ?? throw new JsonException("Query payload cannot be null.");
    }

    private static string DecodeBase64Json(string encoded)
    {
        try
        {
            var bytes = Base64Url.IsValid(encoded)
                ? Base64Url.DecodeFromChars(encoded)
                : Convert.FromBase64String(encoded);

            return Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException ex)
        {
            throw new JsonException("Query parameter 'q' must be valid JSON or Base64/Base64Url-encoded JSON.", ex);
        }
    }
}

/// <summary>
/// MVC model binder that binds a query contract from the <c>?q=</c> query
/// string parameter using the host's configured <see cref="JsonOptions"/>.
/// </summary>
public sealed class QueryPayloadModelBinder<TQuery> : IModelBinder
    where TQuery : new()
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueResult = bindingContext.ValueProvider.GetValue("q");
        var raw = valueResult == ValueProviderResult.None ? null : valueResult.FirstValue;

        var jsonOptions = bindingContext.HttpContext.RequestServices
            .GetService<IOptions<JsonOptions>>()?.Value.JsonSerializerOptions
            ?? CommonJsonOptions.Default;

        try
        {
            var query = QueryPayloadDecoder.Decode<TQuery>(raw, jsonOptions);
            bindingContext.Result = ModelBindingResult.Success(query);
        }
        catch (JsonException ex)
        {
            bindingContext.ModelState.AddModelError("q", ex.Message);
            bindingContext.Result = ModelBindingResult.Failed();
        }

        return Task.CompletedTask;
    }
}
