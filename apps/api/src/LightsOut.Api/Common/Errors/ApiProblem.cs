using Microsoft.AspNetCore.Mvc;

namespace LightsOut.Api.Common.Errors;

/// <summary>Carries what an endpoint chose to <see cref="ApiErrorWriter"/>.</summary>
internal sealed class ApiProblem(string code) : ProblemDetails
{
    public string Code => code;

    /// <summary>Seconds until the next try, from 1. Only with status 429.</summary>
    public int? RetryAfter { get; init; }
}
