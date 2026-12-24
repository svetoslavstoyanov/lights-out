using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LightsOut.Api.Errors;

/// <summary>
/// The answer to every request that fails, as agreed in specs/001-project-setup/contracts/errors.md.
/// </summary>
/// <param name="Code">A stable code, for which the web app has a translated message.</param>
/// <param name="TraceId">The same as in the logs.</param>
/// <param name="Errors">The codes of each invalid field. Only for <c>validation_failed</c>.</param>
public sealed record ApiError(
    int Status,
    [property: Description("Stable code, listed in errors.md")] string Code,
    [property: RegularExpression("^[0-9a-f]{32}$")] string TraceId,
    [property: Description("Codes for each invalid field")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IDictionary<string, string[]>? Errors = null);
