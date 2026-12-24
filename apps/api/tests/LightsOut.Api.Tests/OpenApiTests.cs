using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LightsOut.Api.Tests;

/// <summary>The file that the build writes, with the meaning agreed in contracts/openapi.yaml.</summary>
public class OpenApiTests
{
    private static JsonElement ReadDocument([CallerFilePath] string thisFile = "") =>
        JsonElement.Parse(File.ReadAllText(
            Path.Combine(Path.GetDirectoryName(thisFile)!, "../../openapi/v1.json")));

    [Fact]
    public void TheDocumentIsTheSameOnEveryComputer()
    {
        var document = ReadDocument();

        // Neutral, because the product name is a setting.
        Assert.Equal("Game API", document.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("v1", document.GetProperty("info").GetProperty("version").GetString());
        Assert.False(document.TryGetProperty("servers", out _));
    }

    [Fact]
    public void TheStatusOperationIsDescribed()
    {
        var operation = ReadDocument().GetProperty("paths").GetProperty("/api/v1/status").GetProperty("get");

        Assert.Equal("getStatus", operation.GetProperty("operationId").GetString());
        Assert.Equal("Status", Assert.Single(operation.GetProperty("tags").EnumerateArray()).GetString());
        var answer = operation.GetProperty("responses").GetProperty("200");
        Assert.True(answer.GetProperty("headers").TryGetProperty("Cache-Control", out _));
        Assert.Equal(
            "#/components/schemas/StatusReport",
            answer.GetProperty("content").GetProperty("application/json").GetProperty("schema")
                .GetProperty("$ref").GetString());
    }

    [Fact]
    public void AComponentStateIsOneOfTwoTexts()
    {
        var state = ReadDocument().GetProperty("components").GetProperty("schemas").GetProperty("ComponentState");

        Assert.Equal("string", state.GetProperty("type").GetString());
        Assert.Equal(["ok", "unavailable"], state.GetProperty("enum").EnumerateArray().Select(one => one.GetString()));
    }
}
