using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Net.Http.Headers;

namespace LightsOut.Api.AcceptanceTests.Support;

/// <summary>The current versions of the terms and privacy policy, as the API expects them.</summary>
public static class Terms
{
    // The example of data-model.md of 002. The terms of use have not changed since.
    public const string Version = "2026-12-25";

    // The date that specs/003 gave the policy. That 002's version is refused is a test of its own, in SignUpTests.
    public const string PrivacyVersion = "2026-12-28";
}

/// <summary>What one visitor types into the sign-up form.</summary>
public sealed record SignUpDetails(string Email, string Password, string DisplayName)
{
    /// <summary>Valid details that no other test uses.</summary>
    public static SignUpDetails New() => New(TestData.NewEmail());

    /// <summary>A new name and password for this address.</summary>
    public static SignUpDetails New(string email) =>
        new(email, $"pw-{Guid.NewGuid():N}", $"P{Guid.NewGuid().ToString("N")[..15]}");
}

/// <summary>A session as a browser keeps it: the pair that it sends back and the value of the cookie.</summary>
public sealed record LoginSession(string Pair, string Value);

/// <summary>The requests of contracts/openapi.yaml, as a client sends them.</summary>
public static class AccountRequests
{
    public const string ConfirmEmailPage = "/confirm-email";
    public const string ResetPasswordPage = "/reset-password";
    public const string AccountDeletionsPath = "/api/v1/account-deletions";
    public const string PasswordChangesPath = "/api/v1/password-changes";
    public const string DisplayNameChangesPath = "/api/v1/display-name-changes";

    public static Task<HttpResponseMessage> SignUpAsync(this HttpClient client, SignUpDetails details) =>
        client.PostAsync(
            "/api/v1/accounts",
            new
            {
                email = details.Email,
                password = details.Password,
                displayName = details.DisplayName,
                language = "en",
                isAtLeast16 = true,
                termsVersion = Terms.Version,
                privacyVersion = Terms.PrivacyVersion,
            });

    public static Task<HttpResponseMessage> RequestConfirmationEmailAsync(this HttpClient client, string email) =>
        client.PostAsync("/api/v1/confirmation-emails", new { email });

    public static Task<HttpResponseMessage> ConfirmEmailAsync(this HttpClient client, string token, string password) =>
        client.PostAsync("/api/v1/email-confirmations", new { token, password });

    public static Task<HttpResponseMessage> RequestPasswordResetEmailAsync(this HttpClient client, string email) =>
        client.PostAsync("/api/v1/password-reset-emails", new { email });

    public static Task<HttpResponseMessage> ResetPasswordAsync(this HttpClient client, string token, string password) =>
        client.PostAsync("/api/v1/password-resets", new { token, password });

    /// <summary>
    /// Signs up from a new connection, expects the usual answer and returns the confirmation email
    /// that follows. The address must not have got an email before.
    /// </summary>
    public static async Task<Email> SignUpAndWaitForEmailAsync(this TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await host.Mail.WaitForAsync(details.Email))[0];
    }

    /// <summary>A new player who has signed up and confirmed the email address, but is not logged in.</summary>
    public static async Task<SignUpDetails> ConfirmedPlayerAsync(this TestHost host, SignUpDetails? details = null)
    {
        details ??= SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect();
        using var response = await client.ConfirmEmailAsync(email.TokenFor(ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return details;
    }

    /// <summary>Signs up from a new connection and expects the usual answer.</summary>
    public static async Task SignUpAsync(this TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>Logs in from a new connection, so that no limit of a connection counts.</summary>
    public static async Task<HttpResponseMessage> LogInAsync(this TestHost host, string email, string password)
    {
        using var client = host.Connect();
        return await client.LogInAsync(email, password);
    }

    public static async Task AssertLogsInAsync(this TestHost host, string email, string password)
    {
        using var response = await host.LogInAsync(email, password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>This many logins with a wrong password, each refused as usual.</summary>
    public static async Task FailLogInsAsync(this TestHost host, string email, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await host.LogInAsync(email, "not-the-password-of-sign-up");
            await response.AssertErrorAsync(401, "invalid_credentials");
        }
    }

    /// <summary>Asks for a password reset from a new connection and expects the usual answer.</summary>
    public static async Task RequestResetAsync(this TestHost host, string email)
    {
        using var client = host.Connect();
        using var response = await client.RequestPasswordResetEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>Waits for an email with a reset link whose token is none of the known ones.</summary>
    public static async Task<string> WaitForResetTokenAsync(this TestHost host, string email, params string[] known)
    {
        var token = "";
        await Waiting.UntilAsync(
            async () =>
            {
                token = (await host.Mail.ToAsync(email))
                    .Where(one => one.Links.Any(link => link.AbsolutePath == ResetPasswordPage))
                    .Select(one => one.TokenFor(ResetPasswordPage))
                    .FirstOrDefault(one => !known.Contains(one)) ?? "";
                return token.Length > 0;
            },
            $"no new reset link arrived at {email}");
        return token;
    }

    /// <summary>The state of an email link, as <c>checkEmailLink</c> tells it.</summary>
    public static async Task<string> LinkStateAsync(this TestHost host, string token, string purpose)
    {
        using var client = host.Connect();
        using var response = await client.PostAsync("/api/v1/email-link-checks", new { token, purpose });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        var check = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return check.GetProperty("state").GetString()!;
    }

    public static HttpRequestMessage LogInRequest(string email, string password, bool stayLoggedIn) =>
        new(HttpMethod.Post, new Uri("/api/v1/sessions", UriKind.Relative))
        {
            Content = JsonContent.Create(new { email, password, stayLoggedIn }),
        };

    public static async Task<HttpResponseMessage> LogInAsync(
        this HttpClient client, string email, string password, bool stayLoggedIn = false)
    {
        using var request = LogInRequest(email, password, stayLoggedIn);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Logs a confirmed player in from a browser of its own, which the test then forgets but for the
    /// cookie. Each call starts another session.
    /// </summary>
    public static async Task<LoginSession> LogInPlayerAsync(
        this TestHost host, SignUpDetails player, bool stayLoggedIn = false)
    {
        using var client = host.Connect();
        using var response = await client.LogInAsync(player.Email, player.Password, stayLoggedIn);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var cookie = response.SessionCookie();
        return new(cookie.CookiePair(), cookie.Value.ToString());
    }

    /// <summary>The one cookie that an answer sets.</summary>
    public static SetCookieHeaderValue SessionCookie(this HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies), "the answer sets no cookie");
        return SetCookieHeaderValue.Parse(Assert.Single(cookies));
    }

    /// <summary>The cookie as a browser sends it back.</summary>
    public static string CookiePair(this SetCookieHeaderValue cookie) => $"{cookie.Name}={cookie.Value}";

    /// <summary>Sends a request from a new client that has nothing but this cookie.</summary>
    public static async Task<HttpResponseMessage> SendWithCookieAsync(
        this TestHost host, HttpMethod method, string path, string? cookie)
    {
        using var client = host.Connect();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends JSON with this session cookie, from the connection of this client. Use a client that has
    /// no cookies of its own, so that no other session is sent.
    /// </summary>
    public static async Task<HttpResponseMessage> PostWithCookieAsync(
        this HttpClient client, string path, string? cookie, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary><c>deleteAccount</c> with this cookie, from the connection of this client.</summary>
    public static Task<HttpResponseMessage> DeleteAccountAsync(this HttpClient client, string? cookie, string password) =>
        client.PostWithCookieAsync(AccountDeletionsPath, cookie, new { password });

    /// <summary>
    /// <c>deleteAccount</c> with this cookie, from a new connection, or from that of
    /// <paramref name="address"/> as <see cref="TestHost.Connect"/> takes it.
    /// </summary>
    public static async Task<HttpResponseMessage> DeleteAccountAsync(
        this TestHost host, string? cookie, string password, string? address = null)
    {
        using var client = host.Connect(address);
        return await client.DeleteAccountAsync(cookie, password);
    }

    /// <summary><c>changePassword</c> with this cookie, from the connection of this client.</summary>
    public static Task<HttpResponseMessage> ChangePasswordAsync(
        this HttpClient client, string? cookie, string currentPassword, string newPassword) =>
        client.PostWithCookieAsync(PasswordChangesPath, cookie, new { currentPassword, newPassword });

    /// <summary><c>changePassword</c> with this cookie, from a new connection.</summary>
    public static async Task<HttpResponseMessage> ChangePasswordAsync(
        this TestHost host, string? cookie, string currentPassword, string newPassword)
    {
        using var client = host.Connect();
        return await client.ChangePasswordAsync(cookie, currentPassword, newPassword);
    }

    /// <summary><c>changeDisplayName</c> with this cookie, from the connection of this client.</summary>
    public static Task<HttpResponseMessage> ChangeDisplayNameAsync(
        this HttpClient client, string? cookie, string displayName) =>
        client.PostWithCookieAsync(DisplayNameChangesPath, cookie, new { displayName });

    /// <summary><c>changeDisplayName</c> with this cookie, from a new connection.</summary>
    public static async Task<HttpResponseMessage> ChangeDisplayNameAsync(
        this TestHost host, string? cookie, string displayName)
    {
        using var client = host.Connect();
        return await client.ChangeDisplayNameAsync(cookie, displayName);
    }

    /// <summary>The display name that <c>getAccount</c> shows to the session of this cookie.</summary>
    public static async Task<string> DisplayNameAsync(this TestHost host, string cookie)
    {
        using var response = await host.GetAccountAsync(cookie);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var account = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return account.GetProperty("displayName").GetString()!;
    }

    /// <summary><c>getAccount</c> with only this cookie.</summary>
    public static Task<HttpResponseMessage> GetAccountAsync(this TestHost host, string? cookie) =>
        host.SendWithCookieAsync(HttpMethod.Get, "/api/v1/account", cookie);

    /// <summary>
    /// Everything of an answer that a caller could compare to learn something: status, headers and
    /// body, without what is new in every answer.
    /// </summary>
    public static async Task<string> WholeAnswerAsync(this HttpResponseMessage response)
    {
        var headers = response.Headers.Concat(response.Content.Headers)
            .Where(header => header.Key is not ("Date" or "traceparent"))
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .Select(header => $"{header.Key}: {string.Join(", ", header.Value)}");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        if (body.Length > 0 && JsonNode.Parse(body) is JsonObject error)
        {
            error.Remove("traceId");
            body = error.ToJsonString();
        }

        return $"{(int)response.StatusCode}\n{string.Join('\n', headers)}\n\n{body}";
    }

    /// <summary>
    /// Checks a refusal by a limit for one connection, as contracts/errors.md describes it, and
    /// returns the seconds until the next try.
    /// </summary>
    public static async Task<int> AssertTooManyRequestsAsync(this HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("too_many_requests", error.GetProperty("code").GetString());
        Assert.Equal(429, error.GetProperty("status").GetInt32());
        var seconds = error.GetProperty("retryAfter").GetInt32();
        Assert.True(seconds >= 1, $"retryAfter is {seconds}");
        Assert.Equal(TimeSpan.FromSeconds(seconds), response.Headers.RetryAfter?.Delta);
        return seconds;
    }

    /// <summary>A change that worked: 204 with no body, which no cache may keep.</summary>
    public static async Task AssertNoContentAsync(this HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>An error as contracts/errors.md describes it, with this status and code.</summary>
    public static async Task<JsonElement> AssertErrorAsync(this HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(status, error.GetProperty("status").GetInt32());
        Assert.Equal(code, error.GetProperty("code").GetString());
        return error;
    }

    /// <summary>
    /// Checks a <c>validation_failed</c> that names exactly these fields, each with its code among
    /// those of the field.
    /// </summary>
    public static async Task AssertFieldErrorsAsync(
        this HttpResponseMessage response, params (string Field, string Code)[] expected)
    {
        var error = await response.AssertErrorAsync(400, "validation_failed");
        var errors = error.GetProperty("errors").EnumerateObject().ToDictionary(
            one => one.Name, one => one.Value.EnumerateArray().Select(code => code.GetString()).ToArray());
        Assert.Equal(expected.Select(one => one.Field).Order(), errors.Keys.Order());
        Assert.All(expected, one => Assert.Contains(one.Code, errors[one.Field]));
    }

    /// <summary>A refusal by the lock of the address. Returns the seconds until the next try.</summary>
    public static async Task<int> AssertLockedAsync(this HttpResponseMessage response)
    {
        var error = await response.AssertErrorAsync(429, "login_locked");
        var seconds = error.GetProperty("retryAfter").GetInt32();
        Assert.Equal(TimeSpan.FromSeconds(seconds), response.Headers.RetryAfter?.Delta);
        return seconds;
    }

    private static Task<HttpResponseMessage> PostAsync(this HttpClient client, string path, object body) =>
        client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, TestContext.Current.CancellationToken);
}
