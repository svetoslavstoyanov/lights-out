using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LightsOut.Api.Tests.Common.OpenApi;

/// <summary>
/// Rules for every operation of the file that the build writes. Its single operations need no test: the
/// file is committed, and a check compares it with the code.
/// </summary>
public class OpenApiTests
{
    private static JsonElement ReadDocument([CallerFilePath] string thisFile = "") =>
        JsonElement.Parse(File.ReadAllText(
            Path.Combine(Path.GetDirectoryName(thisFile)!, "../../../../openapi/v1.json")));

    // Only the validators and the web app state them, so that the file does not show a part of the rules.
    [Fact]
    public void NoRequestHasLengthsOrPatterns()
    {
        var requests = ReadDocument().GetProperty("components").GetProperty("schemas").EnumerateObject()
            .Where(schema => schema.Name.EndsWith("Request", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(requests);
        Assert.All(requests, request =>
            Assert.DoesNotContain(
                request.Value.GetProperty("properties").EnumerateObject().SelectMany(field => field.Value.EnumerateObject()),
                rule => rule.Name is "minLength" or "maxLength" or "pattern"));
    }

    // Only declared answers reach the generated client.
    [Fact]
    public void EveryOperationDeclaresItsErrorAnswers()
    {
        var operations = ReadDocument().GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Select(operation => (Name: $"{operation.Name} {path.Name}", operation.Value)))
            .ToArray();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation =>
        {
            var answers = operation.Value.GetProperty("responses");
            // Everything can fail unexpectedly, and a request with a body or values can be wrong.
            Assert.True(answers.TryGetProperty("500", out _), $"{operation.Name} does not declare 500");
            if (operation.Value.TryGetProperty("requestBody", out _) || operation.Value.TryGetProperty("parameters", out _))
            {
                Assert.True(answers.TryGetProperty("400", out _), $"{operation.Name} does not declare 400");
            }

            Assert.All(answers.EnumerateObject().Where(answer => answer.Name[0] is '4' or '5'), answer =>
            {
                var content = Assert.Single(answer.Value.GetProperty("content").EnumerateObject());
                Assert.Equal("application/problem+json", content.Name);
                Assert.Equal(
                    "#/components/schemas/ApiError",
                    content.Value.GetProperty("schema").GetProperty("$ref").GetString());
            });
        });
    }
}
