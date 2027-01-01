using System.Text;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>An answer with the exact text of its body, and the trace ID of its request.</summary>
/// <param name="Text">Status, headers and body, without what is new in every answer.</param>
public sealed record RawAnswer(int Status, string Text, string TraceId);

/// <summary>Requests as a caller can write them by hand, also wrong ones.</summary>
public static class RawRequests
{
    public const string Json = "application/json";

    /// <summary>
    /// Sends these bytes with this content type. Without a body there is no content type either, and
    /// with a type of null the body has none.
    /// </summary>
    public static async Task<RawAnswer> SendRawAsync(
        this HttpClient client,
        string method,
        string path,
        byte[]? body = null,
        string? type = Json,
        string? cookie = null,
        string? accept = null)
    {
        var cancel = TestContext.Current.CancellationToken;
        // As the web server sends it. It finds the lines of this request in the log.
        var traceId = Guid.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{traceId}-00f067aa0ba902b7-01");
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (accept is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept", accept);
        }

        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            if (type is not null)
            {
                request.Content.Headers.TryAddWithoutValidation("Content-Type", type);
            }
        }

        using var response = await client.SendAsync(request, cancel);
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key is not ("Date" or "traceparent"))
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $" | {header.Key}: {string.Join(", ", header.Value)}");
        var text = (await response.Content.ReadAsStringAsync(cancel))
            .Replace($"\"traceId\":\"{traceId}\"", "\"traceId\":\"*\"", StringComparison.Ordinal);
        var status = (int)response.StatusCode;
        return new(status, $"{status}{string.Concat(headers)}{(text.Length > 0 ? " | " : "")}{text}", traceId);
    }

    public static Task<RawAnswer> SendRawAsync(
        this HttpClient client,
        string method,
        string path,
        string body,
        string? type = Json,
        string? cookie = null,
        string? accept = null) =>
        client.SendRawAsync(method, path, Encoding.UTF8.GetBytes(body), type, cookie, accept);

    /// <summary>The whole text of an error, with every header that it has.</summary>
    public static string Error(int status, string code, string more = "") =>
        $$"""{{status}} | Cache-Control: no-store | Content-Type: application/problem+json | {"status":{{status}},"code":"{{code}}","traceId":"*"{{more}}}""";

    /// <summary>The whole text of <c>validation_failed</c> with these fields, written as JSON.</summary>
    public static string Invalid(string errors) => Error(400, "validation_failed", $$""","errors":{{{errors}}}""");
}
