using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.Common;

/// <summary>
/// Reads the body for a controller. It takes the place of the formatter of MVC, which ignores an unknown
/// charset, knows fewer of the others and has JSON options of its own.
/// </summary>
public sealed class JsonBodyFormatter : IInputFormatter, IApiRequestFormatMetadataProvider
{
    /// <summary>An unsupported media type if this is false. A missing body is none, whatever its type.</summary>
    public bool CanRead(InputFormatterContext context)
    {
        var request = context.HttpContext.Request;
        return !HasBody(context.HttpContext) || (request.HasJsonContentType() && HasKnownCharset(request));
    }

    public async Task<InputFormatterResult> ReadAsync(InputFormatterContext context)
    {
        try
        {
            if (HasBody(context.HttpContext)
                && await context.HttpContext.Request.ReadFromJsonAsync(context.ModelType) is { } body)
            {
                return await InputFormatterResult.SuccessAsync(body);
            }
        }
        // The second is a body that is too large or whose connection broke.
        catch (Exception reason) when (reason is JsonException or IOException)
        {
            context.ModelState.TryAddModelException(context.ModelName, reason);
            return await InputFormatterResult.FailureAsync();
        }

        // MVC adds an error for it.
        return await InputFormatterResult.NoValueAsync();
    }

    /// <summary>For the description of the API.</summary>
    public IReadOnlyList<string>? GetSupportedContentTypes(string? contentType, Type objectType) => ["application/json"];

    private static bool HasBody(HttpContext context) =>
        context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;

    private static bool HasKnownCharset(HttpRequest request)
    {
        var charset = MediaTypeHeaderValue.Parse(request.ContentType).Charset;
        try
        {
            return !charset.HasValue || Encoding.GetEncoding(charset.Value) is not null;
        }
        catch (Exception reason) when (reason is ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
