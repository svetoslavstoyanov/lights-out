using System.Text.Json.Serialization;

namespace LightsOut.Api.Features.Accounts.Services;

[JsonConverter(typeof(JsonStringEnumConverter<EmailLinkState>))]
public enum EmailLinkState
{
    [JsonStringEnumMemberName("valid")]
    Valid,

    [JsonStringEnumMemberName("used")]
    Used,

    [JsonStringEnumMemberName("replaced")]
    Replaced,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("unknown")]
    Unknown,
}

public sealed record EmailLinkCheck(EmailLinkState State);
