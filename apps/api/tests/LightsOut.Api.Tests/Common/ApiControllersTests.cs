using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace LightsOut.Api.Tests.Common;

/// <summary>What every controller does with a request, as the endpoints of Minimal API did.</summary>
public class ApiControllersTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>The status with the code of an error, or with the whole body.</summary>
    private static async Task<(string Answer, TestApi Api)> SendAsync(
        string path, byte[]? body, string? type = "application/json", bool kestrel = false)
    {
        await using var api = new TestApi();
        await using var app = api.WithControllers();
        if (kestrel)
        {
            app.UseKestrel();
        }

        using var client = app.CreateClient();
        using var content = body is null ? null : new ByteArrayContent(body);
        if (content is not null && type is not null)
        {
            content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
        }

        using var response = await client.PostAsync(new Uri($"/api/v1/test/{path}", UriKind.Relative), content, Cancel);
        var text = await response.Content.ReadAsStringAsync(Cancel);
        var isError = response.Content.Headers.ContentType?.MediaType == "application/problem+json";
        return ($"{(int)response.StatusCode} {(isError ? JsonElement.Parse(text).GetProperty("code").GetString() : text)}", api);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    // A number that is written as text.
    [InlineData("""{"size":"7"}""")]
    [InlineData("""{"name":7}""")]
    public async Task ABodyThatCannotBeReadIsABadRequest(string? body)
    {
        var (answer, api) = await SendAsync("teams", body is null ? null : Encoding.UTF8.GetBytes(body));

        Assert.Equal("400 bad_request", answer);
        Assert.DoesNotContain(api.Logs.Lines, line => line.StartsWith("Error", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("application/json; charset=utf-16", "utf-16")]
    [InlineData("application/json; charset=iso-8859-1", "iso-8859-1")]
    [InlineData("application/test+json", "utf-8")]
    public async Task ABodyIsReadInItsCharset(string type, string charset)
    {
        var (answer, _) = await SendAsync("teams", Encoding.GetEncoding(charset).GetBytes("""{"name":"Zoë"}"""), type);

        Assert.Equal("200 \"Zoë\"", answer);
    }

    [Theory]
    [InlineData("application/json; charset=made-up")]
    [InlineData("application/json; charset=utf-7")]
    [InlineData("text/json")]
    [InlineData("text/plain")]
    [InlineData(null)]
    public async Task AnotherContentTypeOrCharsetIsUnsupported(string? type)
    {
        var (answer, api) = await SendAsync("teams", "{}"u8.ToArray(), type);

        Assert.Equal("415 unsupported_media_type", answer);
        Assert.DoesNotContain(api.Logs.Lines, line => line.StartsWith("Error", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("application/json", "401 not_logged_in")]
    [InlineData("application/json; charset=made-up", "401 not_logged_in")]
    [InlineData(null, "401 not_logged_in")]
    [InlineData("text/plain", "415 unsupported_media_type")]
    public async Task AnActionIsPrivateAndOnlyAnotherContentTypeIsRefusedBeforeTheSession(string? type, string expected)
    {
        var (answer, _) = await SendAsync("private", "{"u8.ToArray(), type);

        Assert.Equal(expected, answer);
    }

    // Only the real web server has this limit.
    [Fact]
    public async Task ABodyThatIsTooLargeKeepsTheStatusOfTheWebServer()
    {
        var (answer, api) = await SendAsync("small", """{"name":"long enough"}"""u8.ToArray(), kestrel: true);

        Assert.Equal("413 request_failed", answer);
        Assert.DoesNotContain(api.Logs.Lines, line => line.StartsWith("Error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheLogHasTheRouteWithItsFirstSlash()
    {
        var (_, api) = await SendAsync("teams", "{}"u8.ToArray());

        Assert.Contains(api.Logs.Lines, line => line.Contains("[route, /api/v1/test/teams]", StringComparison.Ordinal));
    }
}
