using System.Text.Json.Nodes;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Settings;

namespace LightsOut.Api.Tests.Common.Email;

/// <summary>An email that only tests have, next to the real ones.</summary>
internal static class ExampleEmail
{
    public static EmailKind Kind { get; } = new("example", "displayName", "link");

    /// <summary>The real message files with the texts of this email.</summary>
    public static EmailTexts AddTo(IReadOnlyDictionary<string, string> files, ApiSettings settings) =>
        new(
            settings,
            [.. EmailKind.All, Kind],
            files.ToDictionary(file => file.Key, file =>
            {
                var messages = JsonNode.Parse(file.Value)!;
                messages["email_example_subject"] = $"{file.Key}: Welcome, {{displayName}}";
                messages["email_example_text"] = "Grüße, {displayName}\n{link}";
                return messages.ToJsonString();
            }));
}
