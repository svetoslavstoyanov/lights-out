using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Common.Errors;

/// <summary>Lets a filter of MVC answer with one of the <see cref="ApiErrors"/>. An action returns them as they are.</summary>
internal sealed class RefusalResult(ProblemHttpResult refusal) : ActionResult
{
    public override Task ExecuteResultAsync(ActionContext context) => refusal.ExecuteAsync(context.HttpContext);
}
