using System.Text.Json;
using System.Text.RegularExpressions;
using LightsOut.Api.Common.Settings;

namespace LightsOut.Api.Common.Email;

/// <summary>
/// Writes the texts of emails from the message files of the web app. Making one checks every text, and a
/// test does that with the real files, so that a wrong text never reaches the job of a player.
/// </summary>
public sealed partial class EmailTexts
{
    private const string English = "en";
    private const string Prefix = "email_";
    private const string Footer = Prefix + "footer";
    private const string FilePrefix = "messages/";

    private readonly Dictionary<string, string> _common;
    private readonly HashSet<string> _languages;
    // By language and key.
    private readonly Dictionary<(string Language, string Key), string> _texts = [];

    /// <param name="settings">For the values that every email may show.</param>
    /// <param name="kinds">Every email that has texts.</param>
    /// <param name="files">The content of the message files, by language.</param>
    public EmailTexts(ApiSettings settings, IEnumerable<EmailKind> kinds, IReadOnlyDictionary<string, string> files)
    {
        _common = new()
        {
            ["productName"] = settings.ProductName,
            ["productDomain"] = settings.ProductDomain,
            ["supportEmail"] = settings.SupportEmail,
        };
        _languages = [.. files.Keys];
        var allowed = new Dictionary<string, string[]> { [Footer] = [] };
        foreach (var kind in kinds)
        {
            allowed[SubjectOf(kind)] = allowed[TextOf(kind)] = kind.Values;
        }

        foreach (var (language, json) in files)
        {
            foreach (var message in JsonElement.Parse(json).EnumerateObject()
                .Where(one => one.Name.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                if (!allowed.TryGetValue(message.Name, out var values)
                    || message.Value.ValueKind != JsonValueKind.String
                    || !IsReadable(message.Value.GetString()!, values))
                {
                    throw new InvalidOperationException(
                        $"{message.Name} in {language}.json belongs to no email, or has a placeholder that its email does not know.");
                }

                _texts[(language, message.Name)] = message.Value.GetString()!;
            }
        }

        foreach (var key in allowed.Keys.Where(key => !_texts.ContainsKey((English, key))))
        {
            throw new InvalidOperationException($"{key} is missing in {English}.json.");
        }
    }

    /// <summary>The message files that the build put into the API.</summary>
    public static IReadOnlyDictionary<string, string> ReadFiles()
    {
        var assembly = typeof(EmailTexts).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(FilePrefix, StringComparison.Ordinal))
            .ToDictionary(
                name => name[FilePrefix.Length..],
                name =>
                {
                    using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                    return reader.ReadToEnd();
                });
    }

    /// <summary>This language if it has a message file, otherwise English.</summary>
    public string KnownLanguage(string language) => _languages.Contains(language) ? language : English;

    /// <summary>The email in this language. English fills in what the language does not have.</summary>
    public (string Subject, string Text) Write(
        EmailKind kind, string language, IReadOnlyDictionary<string, string> values) =>
        (Fill(SubjectOf(kind), language, values),
            $"{Fill(TextOf(kind), language, values)}\n\n{Fill(Footer, language, values)}\n".ReplaceLineEndings("\r\n"));

    private static string SubjectOf(EmailKind kind) => $"{Prefix}{kind.Name}_subject";

    private static string TextOf(EmailKind kind) => $"{Prefix}{kind.Name}_text";

    // In one pass, so that a value which looks like a placeholder, such as a display name, stays as it is.
    private string Fill(string key, string language, IReadOnlyDictionary<string, string> values) =>
        Syntax().Replace(
            _texts.TryGetValue((language, key), out var text) ? text : _texts[(English, key)],
            found => found.Groups["escaped"].Success
                ? found.Groups["escaped"].Value
                : _common.GetValueOrDefault(found.Groups["name"].Value) ?? values[found.Groups["name"].Value]);

    private bool IsReadable(string text, string[] values) =>
        Syntax().Matches(text).All(found =>
            found.Groups["escaped"].Success
            || _common.ContainsKey(found.Groups["name"].Value)
            || values.Contains(found.Groups["name"].Value));

    // An escaped character or a placeholder. What is left over is syntax that emails do not support.
    [GeneratedRegex(@"\\(?<escaped>[\\{}])|\{(?<name>\w+)\}|[\\{}]")]
    private static partial Regex Syntax();
}
