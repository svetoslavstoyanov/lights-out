using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LightsOut.Api.AcceptanceTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>One host with its log and high limits for the tests of this file. Each uses a player of its own.</summary>
public sealed class EndpointHost(TestServices services) : IAsyncLifetime
{
    public TestHost Host { get; private set; } = null!;

    public LogLines Logs { get; } = new();

    public async ValueTask InitializeAsync() => Host = await StartAsync("Production", Logs);

    public ValueTask DisposeAsync() => Host.DisposeAsync();

    /// <summary>Starts a host in this environment.</summary>
    public Task<TestHost> StartAsync(string environment, LogLines logs) =>
        services.StartHostAsync(
            new Dictionary<string, string>
            {
                ["environment"] = environment,
                ["LIMIT_LOGINS"] = "10000",
                ["LIMIT_SIGN_UPS"] = "10000",
                ["LIMIT_EMAIL_REQUESTS"] = "10000",
                ["LIMIT_NAME_CHANGES"] = "10000",
            },
            all => all.AddSingleton<ILoggerProvider>(logs));
}

/// <summary>
/// Specs/004, FR-007 and FR-014: what every endpoint does with a request before its own rules, and the
/// whole answers. The endpoints come from the published description, so a new one is tested too. What the
/// fields mean has tests of its own, in the files of the features.
/// </summary>
[Trait("Needs", "Docker")]
public class EndpointTests(EndpointHost shared) : IClassFixture<EndpointHost>
{
    private static readonly Operation[] WithBody = [.. ApiDescription.Operations.Where(one => one.HasBody)];

    private static readonly string[] Methods = ["GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"];

    private TestHost Host => shared.Host;

    private LogLines Logs => shared.Logs;

    // What works

    [Fact(DisplayName = "004 FR-007 each endpoint has the same status, headers, cookie and body as before, and one log line with its route")]
    public async Task EachEndpointAnswersWithItsWholeAnswer()
    {
        // The + is sent as it is, without an escape.
        var id = Guid.NewGuid().ToString("N");
        var player = new SignUpDetails($"player+{id}@test.example", $"pw-{Guid.NewGuid():N}", $"P{id[..15]}");
        var (newName, newPassword, resetPassword) = ($"N{id[..15]}", $"pw-{Guid.NewGuid():N}", $"pw-{Guid.NewGuid():N}");
        using var client = Host.Connect();
        var seen = new List<string>();
        var traceIds = new List<string>();
        var secrets = new List<string> { player.Email, player.Password, player.DisplayName, newName, newPassword, resetPassword };
        string? cookie = null;

        await CallAsync("GET", "status");
        await CallAsync("POST", "accounts", SignUpCalls.Request(player));
        await Host.Mail.WaitForAsync(player.Email);
        await CallAsync("POST", "confirmation-emails", new { email = player.Email });
        var token = (await Host.Mail.WaitForAsync(player.Email, 2))[0].TokenFor(AccountRequests.ConfirmEmailPage);
        secrets.Add(token);
        await CallAsync("POST", "email-link-checks", new { token, purpose = "confirmEmail" });
        await CallAsync("POST", "email-confirmations", new { token, password = player.Password });
        await CallAsync("POST", "sessions", new { email = player.Email, password = player.Password, stayLoggedIn = true });
        await CallAsync("GET", "account");
        await CallAsync("GET", "sessions/current");
        await CallAsync("POST", "display-name-changes", new { displayName = newName });
        await CallAsync("POST", "password-changes", new { currentPassword = player.Password, newPassword });
        await CallAsync("POST", "password-reset-emails", new { email = player.Email });
        var emails = await Host.Mail.WaitForAsync(player.Email, 4);
        var reset = emails.Single(one => one.Links.Any(link => link.AbsolutePath == AccountRequests.ResetPasswordPage))
            .TokenFor(AccountRequests.ResetPasswordPage);
        secrets.Add(reset);
        await CallAsync("POST", "password-resets", new { token = reset, password = resetPassword });
        await CallAsync("POST", "sessions", new { email = player.Email, password = resetPassword, stayLoggedIn = false });
        await CallAsync("DELETE", "sessions/current");
        await CallAsync("POST", "sessions", new { email = player.Email, password = resetPassword, stayLoggedIn = false });
        await CallAsync("POST", "account-deletions", new { password = resetPassword });

        const string Done = " | Cache-Control: no-store";
        const string Found = Done + " | Content-Type: application/json; charset=utf-8 | ";
        const string Session = Done + " | Set-Cookie: session=*; path=/; samesite=lax; httponly";
        const string Stays = Done + " | Set-Cookie: session=*; max-age=34560000; path=/; samesite=lax; httponly";
        const string Removed = Done + " | Set-Cookie: session=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; samesite=lax; httponly";
        Assert.Equal(
            [
                "GET status: 200" + Found + """{"api":"ok","database":"ok","version":"1.2.3","checkedAt":"*+00:00"}""",
                "POST accounts: 202" + Done,
                "POST confirmation-emails: 202" + Done,
                "POST email-link-checks: 200" + Found + """{"state":"valid"}""",
                "POST email-confirmations: 204" + Done,
                "POST sessions: 204" + Stays,
                "GET account: 200" + Found
                    + $$"""{"displayName":"{{player.DisplayName}}","email":"{{player.Email}}"}""",
                "GET sessions/current: 200" + Found + """{"loggedIn":true}""",
                "POST display-name-changes: 204" + Done,
                "POST password-changes: 204" + Stays,
                "POST password-reset-emails: 202" + Done,
                "POST password-resets: 204" + Done,
                "POST sessions: 204" + Session,
                "DELETE sessions/current: 204" + Removed,
                "POST sessions: 204" + Session,
                "POST account-deletions: 204" + Removed,
            ],
            seen);
        // So that a new endpoint is added above.
        Assert.Equal(
            ApiDescription.Operations.Select(one => one.ToString()).Order(StringComparer.Ordinal),
            seen.Select(one => one.Split(':')[0].Replace(" ", " /api/v1/", StringComparison.Ordinal))
                .Distinct().Order(StringComparer.Ordinal));
        for (var number = 0; number < seen.Count; number++)
        {
            var line = await Logs.RequestAsync(traceIds[number]);
            // The same words as the web server uses, as plan.md of 001 agrees.
            Assert.Equal(
                seen[number][..(seen[number].IndexOf(": ", StringComparison.Ordinal) + 5)]
                    .Replace(": ", " ", StringComparison.Ordinal).Replace(" ", " /api/v1/", StringComparison.Ordinal)
                    .Replace(" /api/v1/2", " 2", StringComparison.Ordinal),
                line.Request);
            Assert.Equal(("LightsOut.Api", LogLevel.Information, "LogRequest"), (line.Category, line.Level, line.Event));
            Assert.Equal(
                ["durationMs", "method", "route", "status", "traceId"],
                line.Fields.Keys.Where(name => name != "{OriginalFormat}").Order(StringComparer.Ordinal));
            Assert.Empty(Logs.ProblemsOf(traceIds[number]));
        }

        AssertNotLogged(secrets);

        async Task CallAsync(string method, string name, object? body = null)
        {
            var answer = await client.SendRawAsync(
                method, $"/api/v1/{name}", body is null ? null : JsonSerializer.SerializeToUtf8Bytes(body), cookie: cookie);
            var text = answer.Text;
            if (name == "status")
            {
                // The time is a new one each time.
                var start = text.IndexOf("checkedAt\":\"", StringComparison.Ordinal) + 12;
                var end = text.IndexOf("+00:00", StringComparison.Ordinal);
                Assert.True(DateTime.TryParse(text[start..end], CultureInfo.InvariantCulture, out _), text);
                text = $"{text[..start]}*{text[end..]}";
            }

            // The browser keeps the key that it gets.
            var key = text.Split("session=").ElementAtOrDefault(1)?.Split(';')[0];
            if (key is { Length: > 0 })
            {
                cookie = $"session={key}";
                secrets.Add(key);
                text = text.Replace(key, "*", StringComparison.Ordinal);
            }

            seen.Add($"{method} {name}: {text}");
            traceIds.Add(answer.TraceId);
        }
    }

    // The body

    [Theory(DisplayName = "004 FR-007 a body that cannot be read is a bad request for every endpoint, and the log repeats nothing of it")]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task ABodyThatCannotBeReadIsABadRequest(string environment)
    {
        const string Hidden = "hidden-text-7f3a";
        var logs = new LogLines();
        await using var host = await shared.StartAsync(environment, logs);
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());
        using var client = host.Connect();
        // The last one is cut off.
        string[] bodies = ["", " ", "null", "[]", "5", "true", $"\"{Hidden}\"", "{", "{}x", "{,}", $"// {Hidden}\n{{}}", $$"""{"email":"{{Hidden}}","password":"{{Hidden}}" """];
        var wrong = new List<string>();

        foreach (var operation in WithBody)
        {
            foreach (var body in bodies.Append(null))
            {
                var answer = await client.SendRawAsync(
                    operation.Method, operation.Path, body is null ? null : Encoding.UTF8.GetBytes(body), cookie: session.Pair);
                if (answer.Text != RawRequests.Error(400, "bad_request"))
                {
                    wrong.Add($"{operation} {body ?? "without a body"}: {answer.Text}");
                }

                Assert.Equal($"{operation} 400", (await logs.RequestAsync(answer.TraceId)).Request);
                Assert.Empty(logs.ProblemsOf(answer.TraceId));
            }
        }

        Assert.Empty(wrong);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(Hidden, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "004 FR-007 a value of another JSON type is a bad request, for every field of every endpoint")]
    public async Task AValueOfAnotherTypeIsABadRequest()
    {
        var session = await Host.LogInPlayerAsync(await Host.ConfirmedPlayerAsync());
        using var client = Host.Connect();
        var wrong = new List<string>();

        foreach (var operation in WithBody)
        {
            foreach (var (field, type) in operation.Fields)
            {
                string[] values = type switch
                {
                    "string" => ["1", "true", "[]", "{}"],
                    "boolean" => ["1", "\"true\"", "[]", "{}"],
                    _ => throw new InvalidOperationException($"add wrong values for the type {type} of {field}"),
                };
                foreach (var value in values)
                {
                    var answer = await client.SendRawAsync(
                        operation.Method, operation.Path, $$"""{"{{field}}":{{value}}}""", cookie: session.Pair);
                    if (answer.Text != RawRequests.Error(400, "bad_request"))
                    {
                        wrong.Add($"{operation} {field} {value}: {answer.Text}");
                    }
                }
            }
        }

        Assert.Empty(wrong);
    }

    [Fact(DisplayName = "004 FR-007 another content type than JSON is refused first, also without a session")]
    public async Task AnotherContentTypeIsRefusedBeforeTheSession()
    {
        using var client = Host.Connect();
        var wrong = new List<string>();

        foreach (var operation in WithBody)
        {
            foreach (var type in new[] { "text/plain", "text/json", "application/x-www-form-urlencoded", "multipart/form-data; boundary=a", "application/xml" })
            {
                var answer = await client.SendRawAsync(operation.Method, operation.Path, "{}", type);
                if (answer.Text != RawRequests.Error(415, "unsupported_media_type"))
                {
                    wrong.Add($"{operation} {type}: {answer.Text}");
                }

                // No endpoint takes such a request, so the log names none.
                Assert.Equal($"{operation.Method} - 415", (await Logs.RequestAsync(answer.TraceId)).Request);
            }
        }

        Assert.Empty(wrong);
    }

    [Fact(DisplayName = "004 FR-007 a body without a content type is refused after the session")]
    public async Task ABodyWithoutAContentTypeIsRefusedAfterTheSession()
    {
        var session = await Host.LogInPlayerAsync(await Host.ConfirmedPlayerAsync());
        using var client = Host.Connect();
        var wrong = new List<string>();

        foreach (var operation in WithBody)
        {
            var answer = await client.SendRawAsync(operation.Method, operation.Path, "{}", type: null, session.Pair);
            if (answer.Text != RawRequests.Error(415, "unsupported_media_type"))
            {
                wrong.Add($"{operation}: {answer.Text}");
            }

            Assert.Equal($"{operation} 415", (await Logs.RequestAsync(answer.TraceId)).Request);
        }

        Assert.Empty(wrong);
    }

    // A fixed bug: it was internal_error, with an error in the log.
    [Fact(DisplayName = "004 FR-007 an unknown charset is an unsupported media type for every endpoint with a body, and no error in the log")]
    public async Task AnUnknownCharsetIsAnUnsupportedMediaType()
    {
        var logs = new LogLines();
        await using var host = await shared.StartAsync("Production", logs);
        var session = await host.LogInPlayerAsync(await host.ConfirmedPlayerAsync());
        using var client = host.Connect();
        var wrong = new List<string>();

        foreach (var operation in WithBody)
        {
            var answer = await client.SendRawAsync(
                operation.Method, operation.Path, "{}", "application/json; charset=made-up", session.Pair);
            if (answer.Text != RawRequests.Error(415, "unsupported_media_type"))
            {
                wrong.Add($"{operation}: {answer.Text}");
            }

            // So that every line about the request is there.
            await logs.RequestAsync(answer.TraceId);
        }

        Assert.Empty(wrong);
        // Of any request, because not every line has its trace ID.
        Assert.DoesNotContain(logs.Entries, line => line.Level >= LogLevel.Error);
    }

    // A fixed bug: these were read as a purpose.
    [Fact(DisplayName = "004 FR-007 a purpose of an email link that is not one of the two documented texts is a bad request")]
    public async Task AnUndocumentedPurposeIsABadRequest()
    {
        using var client = Host.Connect();
        var wrong = new List<string>();

        foreach (var purpose in new[] { "0", "1", "\"0\"", "\"confirmEmail, resetPassword\"", "\"ConfirmEmail\"" })
        {
            var answer = await client.SendRawAsync(
                "POST", "/api/v1/email-link-checks", $$"""{"token":"made-up","purpose":{{purpose}}}""");
            if (answer.Text != RawRequests.Error(400, "bad_request"))
            {
                wrong.Add($"{purpose}: {answer.Text}");
            }
        }

        Assert.Empty(wrong);
    }

    // The fields

    /// <summary>The whole list of errors, in its order: the fields as the models declare them, and their codes.</summary>
    private static readonly Dictionary<string, string> AllMissing = new()
    {
        ["accounts"] =
            """
            "password":["required"],"displayName":["required"],"language":["required"],"isAtLeast16":["required"],"termsVersion":["required"],"privacyVersion":["required"],"email":["required"]
            """,
        ["confirmation-emails"] = "\"email\":[\"required\"]",
        ["password-reset-emails"] = "\"email\":[\"required\"]",
        // The purpose is no field that a visitor fills in, so without it the request cannot be read.
        ["email-link-checks"] = "",
        ["email-confirmations"] = "\"token\":[\"required\"],\"password\":[\"required\"]",
        ["password-resets"] = "\"token\":[\"required\"],\"password\":[\"required\"]",
        ["display-name-changes"] = "\"displayName\":[\"required\"]",
        ["password-changes"] = "\"currentPassword\":[\"required\"],\"newPassword\":[\"required\"]",
        ["account-deletions"] = "\"password\":[\"required\"]",
        ["sessions"] = "\"password\":[\"required\"],\"stayLoggedIn\":[\"required\"],\"email\":[\"required\"]",
    };

    [Fact(DisplayName = "004 FR-007 every missing and every null field is required, all in one answer and in their order")]
    public async Task MissingAndNullFieldsAreRequired()
    {
        var session = await Host.LogInPlayerAsync(await Host.ConfirmedPlayerAsync());
        using var client = Host.Connect();
        var expected = new List<string>();
        var seen = new List<string>();

        foreach (var operation in WithBody)
        {
            var name = operation.Path["/api/v1/".Length..];
            var errors = AllMissing[name];
            var answer = errors.Length == 0 ? RawRequests.Error(400, "bad_request") : RawRequests.Invalid(errors);
            var nulls = $"{{{string.Join(',', operation.Fields.Keys.Select(field => $"\"{field}\":null"))}}}";
            foreach (var body in new[] { "{}", nulls, """{"another":1}""" })
            {
                expected.Add($"{name} {body}: {answer}");
                seen.Add($"{name} {body}: {(await client.SendRawAsync(operation.Method, operation.Path, body, cookie: session.Pair)).Text}");
            }
        }

        Assert.Equal(expected, seen);
    }

    [Fact(DisplayName = "004 FR-007 a field that breaks several rules has all their codes, in their order")]
    public async Task AFieldWithSeveralErrorsHasAllTheirCodes()
    {
        var session = await Host.LogInPlayerAsync(await Host.ConfirmedPlayerAsync());
        using var client = Host.Connect();
        var tooLong = new string('ü', 300);
        (string Name, string Body, string Errors)[] cases =
        [
            ("accounts",
                """{"email":"a b","password":"ü","displayName":"-","language":"","isAtLeast16":false,"termsVersion":"1","privacyVersion":"2"}""",
                """
                "password":["too_short","invalid_characters"],"displayName":["too_short","invalid_characters"],"language":["required"],"isAtLeast16":["must_accept"],"termsVersion":["outdated"],"privacyVersion":["outdated"],"email":["invalid_email"]
                """),
            ("accounts",
                $$"""{"email":"{{tooLong}}","password":"{{tooLong}}","displayName":"{{tooLong}}","language":"en"}""",
                """
                "password":["too_long","invalid_characters"],"displayName":["too_long","invalid_characters"],"isAtLeast16":["required"],"termsVersion":["required"],"privacyVersion":["required"],"email":["too_long","invalid_email"]
                """),
            ("password-resets", """{"token":"","password":"ü"}""",
                "\"token\":[\"required\"],\"password\":[\"too_short\",\"invalid_characters\"]"),
            ("password-changes", $$"""{"currentPassword":"{{tooLong}}","newPassword":"{{tooLong}}"}""",
                "\"currentPassword\":[\"too_long\"],\"newPassword\":[\"too_long\",\"invalid_characters\"]"),
            ("display-name-changes", """{"displayName":"-"}""", "\"displayName\":[\"too_short\",\"invalid_characters\"]"),
            ("email-link-checks", $$"""{"token":"{{tooLong}}","purpose":"confirmEmail"}""", "\"token\":[\"too_long\"]"),
            ("sessions", $$"""{"email":"{{tooLong}}","password":"{{tooLong}}","stayLoggedIn":false}""",
                "\"password\":[\"too_long\"],\"email\":[\"too_long\",\"invalid_email\"]"),
        ];

        foreach (var (name, body, errors) in cases)
        {
            var answer = await client.SendRawAsync("POST", $"/api/v1/{name}", body, cookie: session.Pair);
            Assert.Equal($"{name} {RawRequests.Invalid(errors)}", $"{name} {answer.Text}");
        }
    }

    // The method

    [Fact(DisplayName = "004 FR-007 another method is refused with the allowed ones, without a session, for every address")]
    public async Task AnotherMethodIsRefused()
    {
        using var client = Host.Connect();
        var wrong = new List<string>();

        foreach (var address in ApiDescription.Operations.GroupBy(one => one.Path))
        {
            // HTTP gives the methods in Allow no order, so both sides are sorted.
            var allowed = address.Select(one => one.Method).Order(StringComparer.Ordinal).ToArray();
            foreach (var method in Methods.Except(allowed))
            {
                var answer = await client.SendRawAsync(method, address.Key);
                if (WithSortedAllow(answer.Text) != $"405 | Allow: {string.Join(", ", allowed)}{RawRequests.Error(405, "method_not_allowed")[3..]}")
                {
                    wrong.Add($"{method} {address.Key}: {answer.Text}");
                }

                Assert.Equal($"{method} - 405", (await Logs.RequestAsync(answer.TraceId)).Request);
            }
        }

        Assert.Empty(wrong);
    }

    private static string WithSortedAllow(string answer) =>
        Regex.Replace(
            answer,
            @"(?<=^405 \| Allow: )[^|]+?(?= \|)",
            allow => string.Join(", ", allow.Value.Split(", ").Order(StringComparer.Ordinal)));

    private void AssertNotLogged(IEnumerable<string> secrets) =>
        Assert.All(secrets, secret =>
            Assert.DoesNotContain(Logs.Lines, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase)));
}
