using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>One email as it arrived.</summary>
public sealed record Email(string FromName, string FromAddress, string Subject, string Text)
{
    /// <summary>Every web address in the text, in its order.</summary>
    public IReadOnlyList<Uri> Links =>
        [.. Regex.Matches(Text, @"https?://[^\s<>""]+").Select(link => new Uri(link.Value))];

    /// <summary>The one link to this page, such as "/confirm-email".</summary>
    public Uri LinkTo(string path) => Assert.Single(Links, link => link.AbsolutePath == path);

    /// <summary>The token of the one link to this page.</summary>
    public string TokenFor(string path)
    {
        var token = Regex.Match(LinkTo(path).Query, @"[?&]token=([^&]+)");
        Assert.True(token.Success, $"the link to {path} has no token");
        return Uri.UnescapeDataString(token.Groups[1].Value);
    }
}

/// <summary>Reads the emails that Mailpit got.</summary>
public sealed class Mailbox
{
    // One for all tests, as .NET advises.
    private static readonly HttpClient Http = new();
    private readonly Uri mailpit;

    internal Mailbox(Uri address) => mailpit = address;

    /// <summary>The emails to this address that have arrived by now, the newest first.</summary>
    public async Task<IReadOnlyList<Email>> ToAsync(string address)
    {
        var cancel = TestContext.Current.CancellationToken;
        var found = await Http.GetFromJsonAsync<JsonElement>(
            new Uri(mailpit, $"api/v1/search?limit=200&query={Uri.EscapeDataString($"to:\"{address}\"")}"),
            cancel);
        var emails = new List<Email>();
        foreach (var summary in found.GetProperty("messages").EnumerateArray())
        {
            var message = await Http.GetFromJsonAsync<JsonElement>(
                new Uri(mailpit, $"api/v1/message/{summary.GetProperty("ID").GetString()}"),
                cancel);
            var from = message.GetProperty("From");
            emails.Add(new Email(
                from.GetProperty("Name").GetString()!,
                from.GetProperty("Address").GetString()!,
                message.GetProperty("Subject").GetString()!,
                message.GetProperty("Text").GetString()!));
        }

        return emails;
    }

    /// <summary>
    /// Waits until this many emails to the address have arrived, at most 30 seconds (SC-003) of real
    /// time, and returns them, the newest first.
    /// </summary>
    public async Task<IReadOnlyList<Email>> WaitForAsync(string address, int count = 1, TimeSpan? limit = null)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var emails = await ToAsync(address);
            if (emails.Count >= count)
            {
                return emails;
            }

            Assert.True(
                waited.Elapsed < (limit ?? TimeSpan.FromSeconds(30)),
                $"{emails.Count} of {count} emails to {address} arrived");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }
}
