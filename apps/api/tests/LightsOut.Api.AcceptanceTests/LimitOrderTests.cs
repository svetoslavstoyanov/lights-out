using LightsOut.Api.AcceptanceTests.Support;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// Specs/004, FR-007: the order in which a request is checked and counted towards the limits, for each
/// action that has one. How long the limits last and how many they allow is tested in LimitTests,
/// LoginLockTests and DisplayNameTests.
/// </summary>
[Trait("Needs", "Docker")]
public class LimitOrderTests(TestServices services)
{
    private const string Password = "a-password-of-enough-length";

    [Theory(DisplayName = "004 FR-007 the limit of a connection counts only what has a session and can be read and has right fields, and comes after all of these")]
    [InlineData("sessions", $$"""{"email":"nobody@test.example","password":"{{Password}}","stayLoggedIn":false}""", false)]
    [InlineData("email-confirmations", $$"""{"token":"made-up","password":"{{Password}}"}""", false)]
    [InlineData("password-changes", $$"""{"currentPassword":"{{Password}}","newPassword":"{{Password}}"}""", true)]
    [InlineData("account-deletions", $$"""{"password":"{{Password}}"}""", true)]
    [InlineData("confirmation-emails", """{"email":"nobody@test.example"}""", false)]
    [InlineData("password-reset-emails", """{"email":"nobody@test.example"}""", false)]
    [InlineData("accounts", "", false)]
    public async Task OnlyAProperRequestTakesAPlace(string name, string proper, bool isPrivate)
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_LOGINS"] = "2", ["LIMIT_EMAIL_REQUESTS"] = "2", ["LIMIT_SIGN_UPS"] = "2" });
        var session = isPrivate ? (await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync())).Pair : null;
        using var client = host.Connect();
        var path = $"/api/v1/{name}";

        await AssertNotCountedAsync();
        for (var request = 0; request < 2; request++)
        {
            Assert.NotEqual(429, (await SendProperAsync()).Status);
        }

        var refused = await SendProperAsync();
        Assert.Equal(429, refused.Status);
        Assert.Contains("\"code\":\"too_many_requests\"", refused.Text, StringComparison.Ordinal);
        // Over the limit too, each gets its own answer.
        await AssertNotCountedAsync();

        async Task AssertNotCountedAsync()
        {
            for (var request = 0; request < 3; request++)
            {
                Assert.Equal(RawRequests.Error(400, "bad_request"), (await client.SendRawAsync("POST", path, "{", cookie: session)).Text);
                Assert.Equal(RawRequests.Error(400, "bad_request"), (await client.SendRawAsync("POST", path, "", cookie: session)).Text);
                Assert.Contains("\"validation_failed\"", (await client.SendRawAsync("POST", path, "{}", cookie: session)).Text, StringComparison.Ordinal);
                Assert.Equal(415, (await client.SendRawAsync("POST", path, "{}", "text/plain", session)).Status);
                Assert.Equal(415, (await client.SendRawAsync("POST", path, "{}", type: null, session)).Status);
                if (isPrivate)
                {
                    Assert.Equal(401, (await client.SendRawAsync("POST", path, proper)).Status);
                }
            }
        }

        // Only a sign-up needs another name each time.
        Task<RawAnswer> SendProperAsync() => client.SendRawAsync(
            "POST", path, name == "accounts" ? SignUpCalls.Request(SignUpDetails.New()).ToJsonString() : proper, cookie: session);
    }

    [Fact(DisplayName = "004 FR-007 a connection that has reached all its limits can still use every endpoint without one")]
    public async Task TheOtherEndpointsHaveNoLimitOfAConnection()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_LOGINS"] = "1", ["LIMIT_EMAIL_REQUESTS"] = "1", ["LIMIT_SIGN_UPS"] = "1" });
        var player = await host.ConfirmedPlayerAsync();
        var session = (await host.LogInPlayerAsync(player)).Pair;
        using var client = host.Connect();
        for (var request = 0; request < 2; request++)
        {
            using var signUp = await client.SignUpAsync(SignUpDetails.New());
            using var email = await client.RequestConfirmationEmailAsync(TestData.NewEmail());
            using var login = await client.LogInAsync(TestData.NewEmail(), Password);
            Assert.Equal(request == 1, (int)signUp.StatusCode == 429);
            Assert.Equal(request == 1, (int)email.StatusCode == 429);
            Assert.Equal(request == 1, (int)login.StatusCode == 429);
        }

        for (var request = 0; request < 3; request++)
        {
            Assert.Equal(200, (await client.SendRawAsync("GET", "/api/v1/status")).Status);
            Assert.Equal(200, (await client.SendRawAsync("GET", "/api/v1/account", cookie: session)).Status);
            Assert.Equal(204, (await client.SendRawAsync(
                "POST", "/api/v1/display-name-changes", $$"""{"displayName":"{{player.DisplayName}}"}""", cookie: session)).Status);
            Assert.Equal(200, (await client.SendRawAsync(
                "POST", "/api/v1/email-link-checks", """{"token":"made-up","purpose":"resetPassword"}""")).Status);
            Assert.Equal(RawRequests.Error(400, "link_unknown"), (await client.SendRawAsync(
                "POST", "/api/v1/password-resets", $$"""{"token":"made-up","password":"{{Password}}"}""")).Text);
        }

        Assert.Equal(204, (await client.SendRawAsync("DELETE", "/api/v1/sessions/current", cookie: session)).Status);
    }

    // That unreadable bodies and wrong fields do count is FR011RefusedChangesCount in DisplayNameTests.
    [Fact(DisplayName = "004 FR-007 a name change with another content type takes no place in the limit of the account, and is refused before it")]
    public async Task AnotherContentTypeDoesNotCountForTheAccount()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_NAME_CHANGES"] = "2" });
        var player = await host.ConfirmedPlayerAsync();
        var session = (await host.LogInPlayerAsync(player)).Pair;
        using var client = host.Connect();
        var unchanged = $$"""{"displayName":"{{player.DisplayName}}"}""";

        await AssertNotCountedAsync();
        // Without a content type, it counts.
        Assert.Equal(415, (await SendAsync(unchanged, type: null)).Status);
        Assert.Equal(204, (await SendAsync(unchanged)).Status);
        Assert.Equal(429, (await SendAsync(unchanged)).Status);
        Assert.Equal(429, (await SendAsync("{")).Status);
        Assert.Equal(429, (await SendAsync(unchanged, type: null)).Status);
        await AssertNotCountedAsync();

        async Task AssertNotCountedAsync()
        {
            for (var request = 0; request < 3; request++)
            {
                Assert.Equal(RawRequests.Error(415, "unsupported_media_type"), (await SendAsync(unchanged, "text/plain")).Text);
                Assert.Equal(405, (await client.SendRawAsync("GET", AccountRequests.DisplayNameChangesPath, cookie: session)).Status);
            }
        }

        Task<RawAnswer> SendAsync(string body, string? type = RawRequests.Json) =>
            client.SendRawAsync("POST", AccountRequests.DisplayNameChangesPath, body, type, session);
    }
}
