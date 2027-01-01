using System.Text;
using System.Text.Json;
using LightsOut.Api.Tests.Common.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace LightsOut.Api.Tests.Common.Validation;

/// <summary>The fields of a request to a controller, and the limit that comes after them.</summary>
public sealed class ValidationFilterTests : IAsyncDisposable
{
    private readonly TestApi _api = new();
    private readonly WebApplicationFactory<Program> _app;

    public ValidationFilterTests() =>
        _app = _api.WithEndpoints(_ => { }, settings: ("LIMIT_LOGINS", "1")).WithControllers();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private async Task<(int Status, JsonElement Error)> SendAsync(string path, string body)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri($"/api/v1/test/{path}", UriKind.Relative), content, Cancel);
        var text = await response.Content.ReadAsStringAsync(Cancel);
        return ((int)response.StatusCode, text.Length == 0 ? default : JsonElement.Parse(text));
    }

    [Theory]
    // A rule without a code, a field inside another and one in a list, with the names of the request.
    [InlineData("teams", """{"name":"AB","size":11,"base":{"cityName":"Far too long"},"drivers":[{"nick":"Ada"},{"nick":"A"}]}""",
        """{"name":["too_short"],"size":["invalid"],"base.cityName":["too_long"],"drivers[1].nick":["too_short"]}""")]
    // The fields of the request itself come before the one that it inherits.
    [InlineData("tickets", """{"email":"a","code":"A"}""", """{"code":["too_short","invalid_characters"],"email":["invalid_email"]}""")]
    [InlineData("tickets", """{"email":"","code":null}""", """{"code":["required"],"email":["required"]}""")]
    [InlineData("tickets", """{"email":"  ","code":"  "}""", """{"code":["too_short","invalid_characters"],"email":["required"]}""")]
    public async Task InvalidFieldsAreListedWithTheirCodesInTheirOrder(string path, string body, string errors)
    {
        var (status, error) = await SendAsync(path, body);

        Assert.Equal((400, "validation_failed"), (status, error.GetProperty("code").GetString()));
        Assert.Equal(errors, error.GetProperty("errors").GetRawText());
    }

    [Fact]
    public async Task OnlyARequestWithRightFieldsTakesAPlaceInTheLimitOfTheConnection()
    {
        const string Right = """{"email":"a@example.com","code":"abc"}""";
        foreach (var body in new[] { "{", "{}", "{}" })
        {
            Assert.Equal(400, (await SendAsync("tickets", body)).Status);
        }

        Assert.Equal(204, (await SendAsync("tickets", Right)).Status);
        var (status, error) = await SendAsync("tickets", Right);
        Assert.Equal((429, "too_many_requests"), (status, error.GetProperty("code").GetString()));
        // Over the limit, the fields are still checked first.
        Assert.Equal(400, (await SendAsync("tickets", "{}")).Status);
    }

    [Fact]
    public async Task AnActionIsDescribedWithItsFieldsAndErrors()
    {
        var provider = _app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var text = await (await provider.GetOpenApiDocumentAsync(Cancel)).SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, Cancel);
        var document = JsonElement.Parse(text);

        var fields = document.GetProperty("components").GetProperty("schemas").GetProperty("Ticket");
        Assert.Equal(["email", "code"], fields.GetProperty("required").EnumerateArray().Select(one => one.GetString()));
        Assert.Equal("""{"type":"string"}""", JsonSerializer.Serialize(fields.GetProperty("properties").GetProperty("code")));
        Assert.Equal("email", fields.GetProperty("properties").GetProperty("copyTo").GetProperty("format").GetString());

        var operation = Operation("tickets");
        Assert.True(operation.GetProperty("requestBody").GetProperty("required").GetBoolean());
        Assert.Equal(["application/json"],
            operation.GetProperty("requestBody").GetProperty("content").EnumerateObject().Select(one => one.Name));
        Assert.Equal(
            ["204: No Content", "429: too_many_requests", "400: validation_failed or bad_request", "500: Unexpected failure"],
            AnswersOf(operation));
        Assert.True(operation.GetProperty("responses").GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        Assert.Equal(["application/problem+json"],
            operation.GetProperty("responses").GetProperty("429").GetProperty("content").EnumerateObject().Select(one => one.Name));
        Assert.False(operation.TryGetProperty("security", out _));
        Assert.Contains("401: not_logged_in", AnswersOf(Operation("private")));
        Assert.True(Operation("private").TryGetProperty("security", out _));

        JsonElement Operation(string name) => document.GetProperty("paths").GetProperty($"/api/v1/test/{name}").GetProperty("post");
        static IEnumerable<string> AnswersOf(JsonElement operation) => operation.GetProperty("responses").EnumerateObject()
            .Select(one => $"{one.Name}: {one.Value.GetProperty("description").GetString()}");
    }
}
