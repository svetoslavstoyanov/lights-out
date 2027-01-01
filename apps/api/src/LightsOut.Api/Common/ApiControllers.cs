using System.Net.Mime;
using LightsOut.Api.Common.Errors;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Common.Validation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LightsOut.Api.Common;

/// <summary>What is the same for all controllers.</summary>
public static class ApiControllers
{
    public static void AddApiControllers(this IServiceCollection services)
    {
        services.AddValidators(typeof(Program).Assembly);
        services
            .AddControllers(options =>
            {
                options.InputFormatters.Clear();
                options.InputFormatters.Add(new JsonBodyFormatter());
                // MVC has no rules of its own, such as that a field which cannot be null is required.
                options.ModelValidatorProviders.Clear();
                options.Filters.Add(new ValidationFilter());
                options.Conventions.Add(new EveryAction());
            })
            .ConfigureApiBehaviorOptions(options =>
            {
                // An error status without a body, which the error writer then fills.
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = context => new StatusCodeResult(StatusOf(context.ModelState));
            });
    }

    /// <summary>The body could not be read. Only the web server has another status for it, such as 413.</summary>
    private static int StatusOf(ModelStateDictionary problems) =>
        problems.Values.SelectMany(one => one.Errors).Select(one => one.Exception)
            .OfType<BadHttpRequestException>().FirstOrDefault()?.StatusCode ?? StatusCodes.Status400BadRequest;

    /// <summary>
    /// Makes an action private, unless it has <c>[AllowAnonymous]</c>, and describes the errors that it
    /// does not describe itself.
    /// </summary>
    private sealed class EveryAction : IActionModelConvention
    {
        public void Apply(ActionModel action)
        {
            var body = action.Parameters.SingleOrDefault(one => one.BindingInfo?.BindingSource == BindingSource.Body);
            foreach (var endpoint in action.Selectors.Select(one => one.EndpointMetadata))
            {
                endpoint.Add(new AuthorizeAttribute());
                if (body is not null)
                {
                    // Another content type is refused before the session, and the error writer finds the
                    // names of the fields.
                    endpoint.Add(new AcceptsMetadata([MediaTypeNames.Application.Json], body.ParameterType));
                }
            }

            if (body is not null)
            {
                Describe(action, StatusCodes.Status400BadRequest, "validation_failed or bad_request");
            }

            if (action.Selectors.Any(one => PrivateEndpoints.NeedsSession(one.EndpointMetadata)))
            {
                Describe(action, StatusCodes.Status401Unauthorized, "not_logged_in");
            }

            Describe(action, StatusCodes.Status500InternalServerError, "Unexpected failure");
        }

        private static void Describe(ActionModel action, int status, string description)
        {
            if (!action.Filters.OfType<IApiResponseMetadataProvider>().Any(one => one.StatusCode == status))
            {
                action.Filters.Add(new ProducesResponseTypeAttribute(
                    typeof(ApiError), status, MediaTypeNames.Application.ProblemJson)
                { Description = description });
            }
        }
    }
}
