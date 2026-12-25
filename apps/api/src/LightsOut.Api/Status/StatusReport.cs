using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace LightsOut.Api.Status;

[JsonConverter(typeof(JsonStringEnumConverter<ComponentState>))]
public enum ComponentState
{
    [JsonStringEnumMemberName("ok")]
    Ok,

    [JsonStringEnumMemberName("unavailable")]
    Unavailable,
}

/// <param name="CheckedAt">When the check ended, in UTC.</param>
public sealed record StatusReport(
    ComponentState Api,
    ComponentState Database,
    [property: MinLength(1)] string Version,
    DateTimeOffset CheckedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null);
