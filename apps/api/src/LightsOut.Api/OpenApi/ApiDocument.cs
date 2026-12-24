using Microsoft.OpenApi;

namespace LightsOut.Api.OpenApi;

public static class ApiDocument
{
    /// <summary>
    /// Describes the API in the file that the build writes. It must be the same on every computer,
    /// so its title is neutral: the product name is a setting.
    /// </summary>
    public static void AddApiDocument(this IServiceCollection services) =>
        services.AddOpenApi("v1", options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo { Title = "Game API", Version = "v1" };
                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // ASP.NET Core lists the values of an enum without saying that they are texts.
                if (context.JsonTypeInfo.Type.IsEnum)
                {
                    schema.Type = JsonSchemaType.String;
                }

                return Task.CompletedTask;
            });
        });
}
