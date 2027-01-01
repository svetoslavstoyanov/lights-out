using System.ComponentModel.DataAnnotations;
using System.Text.Json;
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
                foreach (var header in context.Description.ActionDescriptor.EndpointMetadata.OfType<ResponseHeaderAttribute>())
                {
                    AddHeader(operation.Responses![$"{header.Status}"], header.Name, header.Description);
                }

                if (PrivateEndpoints.NeedsSession(context.Description.ActionDescriptor.EndpointMetadata))
                {
                    operation.Security =
                    [
                        new() { [new OpenApiSecuritySchemeReference(Session, context.Document)] = [] },
                    ];
                    operation.Responses!["401"].Description = "not_logged_in";
                }

                if (operation.Responses!.TryGetValue("429", out var refusal))
                {
                    AddHeader(refusal, "Retry-After", "Seconds until the next try");
                }

                return Task.CompletedTask;
            });
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // ASP.NET Core does not say that the values of an enum are texts, and knows them only with its
                // own converter.
                if (context.JsonTypeInfo.Type is { IsEnum: true } type)
                {
                    schema.Type = JsonSchemaType.String;
                    schema.Enum = [.. Enum.GetValues(type).Cast<object>().Select(value => JsonSerializer.SerializeToNode(value, type)!)];
                }

                // A field that is left out when it is null is never sent as null.
                // A required field can be null in C#, but the check refuses it.
                var attributes = context.JsonPropertyInfo?.AttributeProvider?.GetCustomAttributes(inherit: false) ?? [];
                if (attributes.Any(one =>
                    one is JsonIgnoreAttribute { Condition: JsonIgnoreCondition.WhenWritingNull } or RequiredAttribute or RequiredFieldAttribute))
                {
                    schema.Type &= ~JsonSchemaType.Null;
                }

                if (attributes.Any(one => one is EmailFormatAttribute or EmailFieldAttribute))
                {
                    schema.Format = "email";
                }

                // In the order of the fields.
                string[] required =
                [
                    .. context.JsonTypeInfo.Properties
                        .Where(one => schema.Required?.Contains(one.Name) == true
                            || one.AttributeProvider?.IsDefined(typeof(RequiredFieldAttribute), inherit: false) == true)
                        .Select(one => one.Name),
                ];
                if (required.Length > 0)
                {
                    schema.Required = new HashSet<string>(required);
                }

                return Task.CompletedTask;
            });
        });

    private static void AddHeader(IOpenApiResponse answer, string name, string description)
    {
        var described = (OpenApiResponse)answer;
        described.Headers ??= new Dictionary<string, IOpenApiHeader>();
        described.Headers[name] = new OpenApiHeader
        {
            Description = description,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        };
    }
}
