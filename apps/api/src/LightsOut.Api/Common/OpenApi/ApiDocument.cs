using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Common.Validation;
using Microsoft.OpenApi;

namespace LightsOut.Api.Common.OpenApi;

public static class ApiDocument
{
    private const string Session = "session";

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
                document.AddComponent(Session, new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Cookie,
                    Name = Session,
                });
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (PrivateEndpoints.NeedsSession(context.Description.ActionDescriptor.EndpointMetadata))
                {
                    operation.Security =
                    [
                        new() { [new OpenApiSecuritySchemeReference(Session, context.Document)] = [] },
                    ];
                    operation.Responses!["401"].Description = "not_logged_in";
                }

                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // ASP.NET Core lists the values of an enum without saying that they are texts.
                if (context.JsonTypeInfo.Type.IsEnum)
                {
                    schema.Type = JsonSchemaType.String;
                }

                // A field that is left out when it is null is never sent as null.
                // A required field can be null in C#, but the check refuses it.
                var attributes = context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(inherit: false) ?? [];
                if (attributes.Any(one =>
                    one is JsonIgnoreAttribute { Condition: JsonIgnoreCondition.WhenWritingNull } or RequiredAttribute))
                {
                    schema.Type &= ~JsonSchemaType.Null;
                }

                if (attributes.Any(one => one is EmailFormatAttribute))
                {
                    schema.Format = "email";
                }

                return Task.CompletedTask;
            });
        });
}
