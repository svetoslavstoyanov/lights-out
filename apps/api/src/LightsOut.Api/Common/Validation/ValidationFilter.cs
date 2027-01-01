using FluentValidation;
using LightsOut.Api.Common.Errors;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LightsOut.Api.Common.Validation;

/// <summary>
/// Checks the body of every action with its validator, and fails if it has none. It is a global filter, so
/// it runs after the body is read and before the filters of the action, such as the limit of a connection.
/// </summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        foreach (var body in context.ActionDescriptor.Parameters
            .Where(one => one.BindingInfo?.BindingSource == BindingSource.Body))
        {
            var validator = (IValidator)http.RequestServices.GetRequiredService(
                typeof(IValidator<>).MakeGenericType(body.ParameterType));
            // Without the signal of a browser that hangs up, which must not stop a change that it asked for.
            var result = await validator.ValidateAsync(
                new ValidationContext<object>(context.ActionArguments[body.Name]!), CancellationToken.None);
            if (!result.IsValid)
            {
                context.Result = new RefusalResult(ApiErrors.InvalidFields(
                    [.. result.Errors.Select(error => (error.PropertyName, error.ErrorCode))]));
                return;
            }
        }

        await next();
    }
}
