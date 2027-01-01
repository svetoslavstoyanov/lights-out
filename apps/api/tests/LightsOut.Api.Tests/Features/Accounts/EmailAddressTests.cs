using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>Every request with an email address checks it in the same way. No database is needed to refuse one.</summary>
public class EmailAddressTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static TheoryData<string, string, string> Refused()
    {
        var cases = new TheoryData<string, string, string>();
        foreach (var path in new[] { "accounts", "confirmation-emails", "password-reset-emails", "sessions" })
        {
            cases.Add(path, "  ", "required");
            cases.Add(path, "two words@example.com", "invalid_email");
            // Not a character, and the only one that .NET cannot bring into the normal form.
            cases.Add(path, "a\uFFFE@example.com", "invalid_email");
            // This letter becomes two in the normal form.
            cases.Add(path, $"{new string('\u0958', 200)}@example.com", "too_long");
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public async Task AWrongAddressIsRefusedWithItsCode(string path, string email, string code)
    {
        await using var api = new TestApi();
        using var client = api.CreateClient();
        using var content = new StringContent(
            new JsonObject { ["email"] = email }.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await client.PostAsync(new Uri($"/api/v1/{path}", UriKind.Relative), content, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = JsonElement.Parse(await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("validation_failed", error.GetProperty("code").GetString());
        Assert.Equal($"[\"{code}\"]", error.GetProperty("errors").GetProperty("email").GetRawText());
    }
}
