using System.Text.Json.Serialization;

namespace LightsOut.Api.Errors;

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
}
