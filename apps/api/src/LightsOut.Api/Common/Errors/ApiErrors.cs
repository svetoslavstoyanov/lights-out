using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Common.Errors;

/// <summary>Makes every error of the API an <see cref="ApiError"/>.</summary>
public static class ApiErrors
{
    public static void AddApiErrors(this IServiceCollection services)
    {
        // The first writer that can write is used, so it comes before the one of ASP.NET Core.
        services.AddSingleton<IProblemDetailsWriter, ApiErrorWriter>();
        services.AddProblemDetails();
        // .NET's own check of the request models.
        services.AddValidation();
        services.ConfigureHttpJsonOptions(options =>
            // Otherwise, the text "7" would be read as a number.
            options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
    }

    /// <summary>It must come after the request log and before everything else that answers.</summary>
    public static void UseApiErrors(this WebApplication app)
    {
        // Exceptions, in development too, where a page with their text would come instead.
        app.UseExceptionHandler();
        // Error answers without a body, such as those for an unknown address.
        app.UseStatusCodePages();
    }

    /// <summary>An error with a code of its own, such as 401 with <c>invalid_credentials</c>.</summary>
    public static ProblemHttpResult Problem(int status, string code) =>
        TypedResults.Problem(new ApiProblem(code) { Status = status });

    /// <summary>
    /// A refusal that ends by itself: status 429 with the time to wait, rounded up so that a caller
    /// who waits that long is not too early.
    /// </summary>
    public static ProblemHttpResult TooManyRequests(string code, TimeSpan wait) =>
        TypedResults.Problem(new ApiProblem(code)
        {
            Status = StatusCodes.Status429TooManyRequests,
            RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)),
        });

    /// <summary>
    /// Invalid fields in their order. An endpoint uses it only for what it alone can find, such as a name
    /// that is <c>taken</c>.
    /// </summary>
    public static ProblemHttpResult InvalidFields(params (string Name, string Code)[] fields) =>
        TypedResults.Problem(new HttpValidationProblemDetails(
            fields.GroupBy(field => field.Name, field => field.Code)
                .ToDictionary(field => field.Key, field => field.ToArray())));
}
