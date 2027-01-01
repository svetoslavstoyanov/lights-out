using System.Diagnostics;
using System.Globalization;
using System.Net.Mime;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Common.Errors;

/// <summary>
/// Writes each error that ASP.NET Core describes, for a failure, an empty answer or an invalid
/// field, and each that an endpoint chose with <see cref="ApiErrors"/>, as an <see cref="ApiError"/>.
/// The texts in that description are not used.
/// </summary>
public sealed partial class ApiErrorWriter(IOptions<JsonOptions> json) : IProblemDetailsWriter
{
    // Also for a caller that does not ask for JSON. ASP.NET Core would send it plain text.
    public bool CanWrite(ProblemDetailsContext context) => true;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        var response = context.HttpContext.Response;
        response.Headers.CacheControl = "no-store";
        var fields = (context.ProblemDetails as HttpValidationProblemDetails)?.Errors;
        var problem = context.ProblemDetails as ApiProblem;
        if (problem?.RetryAfter is int seconds)
        {
            response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        var error = new ApiError(
            response.StatusCode,
            problem?.Code ?? (fields is null ? CodeOf(response.StatusCode) : "validation_failed"),
            // ASP.NET Core starts one for every request.
            Activity.Current!.TraceId.ToString(),
            fields is null ? null : ToCodes(fields, context.HttpContext),
            problem?.RetryAfter);
        return new(response.WriteAsJsonAsync(error, options: null, MediaTypeNames.Application.ProblemJson));
    }

    private static string CodeOf(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "bad_request",
        StatusCodes.Status404NotFound => "not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status415UnsupportedMediaType => "unsupported_media_type",
        >= 500 => "internal_error",
        _ => "request_failed",
    };

    private Dictionary<string, string[]> ToCodes(IDictionary<string, string[]> fields, HttpContext context)
    {
        var body = context.GetEndpoint()?.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType;
        return fields
            // A part of the address and a field of the body can have the same name.
            .GroupBy(field => ToRequestName(field.Key, body), field => field.Value)
            .ToDictionary(
                field => field.Key,
                // A rule without a code has the name of its validator, such as InclusiveBetweenValidator.
                field => field.SelectMany(codes => codes)
                    .Select(code => Code().IsMatch(code) ? code : "invalid").ToArray());
    }

    /// <summary>
    /// Turns a path of C# names, such as <c>Drivers[0].Name</c>, into the names of the JSON request.
    /// </summary>
    private string ToRequestName(string path, Type? body)
    {
        var options = json.Value.SerializerOptions;
        var type = body;
        var names = new List<string>();
        foreach (var part in path.Split('.'))
        {
            var name = part.Split('[')[0];
            var property = type is null
                ? null
                : options.GetTypeInfo(type).Properties
                    .FirstOrDefault(one => (one.AttributeProvider as MemberInfo)?.Name == name);
            // Without a property, it is a parameter of the endpoint, such as a list that is the whole body.
            type = property?.PropertyType ?? type;
            if (part.Length > name.Length && type is not null)
            {
                type = options.GetTypeInfo(type).ElementType;
            }

            names.Add((property?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(name)) + part[name.Length..]);
        }

        return string.Join('.', names);
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex Code();
}
