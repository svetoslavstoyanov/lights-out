using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using LightsOut.Api.AcceptanceTests.Support;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// FR-010 and FR-020 for sign-ups and requests for a confirmation email. The limits of logins are
/// in LoginLockTests, and those of password resets in PasswordResetTests. To one address, sign-ups
/// and requests for a new confirmation link have a limit each, both with the number of
/// LIMIT_OTHER_EMAILS_PER_ADDRESS.
/// </summary>
[Trait("Needs", "Docker")]
public class LimitTests(TestServices services)
{
    /// <summary>
    /// The two kinds of request that are tested here. Each has a limit for one connection and one
    /// for the emails to one address.
    /// </summary>
    public enum Kind
    {
        SignUp,
        ConfirmationEmail,
    }

    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    // Limits for one connection

    [Theory(DisplayName = "FR-010 the limit for one connection is 10 by default and can be changed")]
    [InlineData(Kind.SignUp, null, 10)]
    [InlineData(Kind.SignUp, "2", 2)]
    [InlineData(Kind.ConfirmationEmail, null, 10)]
    [InlineData(Kind.ConfirmationEmail, "2", 2)]
    public async Task TheLimitForOneConnection(Kind kind, string? setting, int allowed)
    {
        await using var host = await services.StartHostAsync(
            setting is null ? null : Limit(kind, setting));
        using var client = host.Connect();

        await AssertAcceptedAsync(client, kind, allowed);

        using var refused = await SendAsync(client, kind);
        var seconds = await refused.AssertTooManyRequestsAsync();
        Assert.InRange(seconds, 3500, 3600);
        // What is refused is not done.
        if (kind == Kind.SignUp)
        {
            Assert.Equal(allowed, await host.CountRowsAsync("Accounts"));
        }

        // The other kind of request and another connection have places of their own.
        await AssertAcceptedAsync(client, kind == Kind.SignUp ? Kind.ConfirmationEmail : Kind.SignUp, 1);
        using var other = host.Connect();
        await AssertAcceptedAsync(other, kind, 1);
    }

    [Fact(DisplayName = "FR-010 the window slides: retryAfter is the time until the next allowed request, and refused requests do not count")]
    public async Task RetryAfterIsTheTimeUntilTheNextAllowedRequest()
    {
        const Kind kind = Kind.SignUp;
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        var sinceFirst = Stopwatch.StartNew();
        await AssertAcceptedAsync(client, kind, 1);
        host.Clock.Advance(TimeSpan.FromMinutes(20));
        await AssertAcceptedAsync(client, kind, 9);

        // The first request leaves the window after 40 more minutes.
        using var refused = await SendAsync(client, kind);
        var seconds = await refused.AssertTooManyRequestsAsync();
        Assert.InRange(seconds, 2400 - (int)sinceFirst.Elapsed.TotalSeconds - 1, 2400);

        for (var again = 0; again < 5; again++)
        {
            using var more = await SendAsync(client, kind);
            Assert.InRange(await more.AssertTooManyRequestsAsync(), 1, seconds);
        }

        host.Clock.Advance(TimeSpan.FromSeconds(seconds));

        // Only the first one has left the window.
        await AssertAcceptedAsync(client, kind, 1);
        using var next = await SendAsync(client, kind);
        // 20 minutes after the first one left, give or take what the requests took on the real clock:
        // the second was counted a little more than 20 minutes after the first, and time has passed since.
        var elapsed = (int)sinceFirst.Elapsed.TotalSeconds + 1;
        Assert.InRange(await next.AssertTooManyRequestsAsync(), 1200 - elapsed, 1200 + elapsed);
    }

    [Fact(DisplayName = "FR-010 requests at the same moment cannot pass the limit together")]
    public async Task RequestsAtTheSameMomentCannotPassTheLimit()
    {
        const Kind kind = Kind.SignUp;
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();

        var answers = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => SendAsync(client, kind)));

        var statuses = answers.Select(answer => answer.StatusCode).ToArray();
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        Assert.Equal(10, statuses.Count(status => status == HttpStatusCode.Accepted));
        Assert.Equal(15, statuses.Count(status => status == HttpStatusCode.TooManyRequests));
    }

    // The visitor's address

    [Fact(DisplayName = "FR-010 only a web server in TRUSTED_NETWORK tells the visitor's address, and another caller cannot fake it")]
    public async Task ACallerFromAnotherComputerCannotFakeItsAddress()
    {
        const Kind kind = Kind.SignUp;
        var settings = Limit(kind, "2");
        settings["TRUSTED_NETWORK"] = "10.20.0.0/16";
        await using var host = await services.StartHostAsync(settings);

        await AssertAcceptedFromAsync(host, kind, "203.0.113.9", "192.0.2.1");
        await AssertAcceptedFromAsync(host, kind, "203.0.113.9", "192.0.2.2");
        await AssertRefusedFromAsync(host, kind, "203.0.113.9", "192.0.2.3");
        await AssertRefusedFromAsync(host, kind, "203.0.113.9", null);

        // Another computer is another connection, whatever it claims.
        await AssertAcceptedFromAsync(host, kind, "203.0.113.10", "192.0.2.1");

        // A server of the trusted network is believed, and the visitor that it names counts.
        await AssertAcceptedFromAsync(host, kind, "10.20.3.4", "192.0.2.50");
        await AssertAcceptedFromAsync(host, kind, "10.20.3.4", "192.0.2.50");
        await AssertRefusedFromAsync(host, kind, "10.20.200.1", "192.0.2.50");
        await AssertAcceptedFromAsync(host, kind, "10.20.3.4", "192.0.2.51");
    }

    [Fact(DisplayName = "FR-010 an IPv6 connection counts by its first 64 bits")]
    public async Task AnIpv6ConnectionCountsByItsFirst64Bits()
    {
        const Kind kind = Kind.SignUp;
        await using var host = await services.StartHostAsync(Limit(kind, "2"));
        using var one = host.Connect("2001:db8:1:2::1");
        using var sameHome = host.Connect("2001:db8:1:2:ffff:ffff:ffff:ffff");
        using var nextHome = host.Connect("2001:db8:1:3::1");

        await AssertAcceptedAsync(one, kind, 1);
        await AssertAcceptedAsync(sameHome, kind, 1);
        using var refused = await SendAsync(one, kind);
        await refused.AssertTooManyRequestsAsync();
        using var refusedToo = await SendAsync(sameHome, kind);
        await refusedToo.AssertTooManyRequestsAsync();

        await AssertAcceptedAsync(nextHome, kind, 2);
        // IPv4 addresses written as IPv6 share their first 64 bits, but are separate connections.
        foreach (var address in new[] { "::ffff:198.51.100.1", "::ffff:198.51.100.2" })
        {
            using var client = host.Connect(address);
            await AssertAcceptedAsync(client, kind, 2);
        }
    }

    // Limits of emails to one address

    [Fact(DisplayName = "FR-010 after 3 requests for a new link to one address the answer is the same, without an email, and the newest link works")]
    public async Task TheFourthLinkEmailToOneAddressIsNotSent()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(details);
        var first = await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 2);
        await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 3);
        await RequestAsync(host, details.Email);
        var newest = (await host.Mail.WaitForAsync(details.Email, 4))[0];

        var fourth = await RequestAsync(host, details.Email.ToUpperInvariant());
        var fifth = await RequestAsync(host, details.Email);

        Assert.Equal(first, fourth);
        Assert.Equal(first, fifth);
        // Another address still gets its email.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(newest.TokenFor(AccountRequests.ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        await host.DisposeAsync();
        Assert.Equal(4, (await host.Mail.ToAsync(details.Email)).Count);
    }

    [Fact(DisplayName = "FR-010 sign-ups, new links and reset emails of one address have limits of their own, which an address without an account does not use up")]
    public async Task EachKindOfEmailToOneAddressHasItsOwnLimit()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();
        using var client = host.Connect();
        for (var request = 0; request < 4; request++)
        {
            await RequestAsync(host, address);
            await host.RequestResetAsync(address);
        }

        // Emails wait in one line, so after this one those requests have been dealt with.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());
        var emails = 0;

        // 3 of each kind arrive: sign-ups, then new links, then reset emails.
        Func<Task>[] kinds =
        [
            () => host.SignUpAsync(SignUpDetails.New(address)),
            () => RequestAsync(host, address),
            () => host.RequestResetAsync(address),
        ];
        foreach (var send in kinds)
        {
            for (var request = 0; request < 3; request++)
            {
                await send();
                await host.Mail.WaitForAsync(address, ++emails);
            }

            await send();
        }

        await host.DisposeAsync();
        Assert.Equal(9, (await host.Mail.ToAsync(address)).Count);
    }

    // A request for a link counts only for an unconfirmed account. If it used up the sign-ups of
    // the address, a sign-up after it would reserve no name, except for a confirmed account.
    [Fact(DisplayName = "FR-010 FR-011 a stranger who asks for new links and then signs up with a new name cannot tell a new, an unconfirmed and a confirmed address apart")]
    public async Task LinkRequestsDoNotShowWhetherAnAddressHasAnAccount()
    {
        await using var host = await services.StartHostAsync();
        var unconfirmed = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(unconfirmed);
        var confirmed = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(confirmed);
        using (var client = host.Connect())
        {
            using var response = await client.ConfirmEmailAsync(email.TokenFor(AccountRequests.ConfirmEmailPage), confirmed.Password);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        // The emails of the setup leave the window of one hour.
        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        var seen = new List<List<string>>();

        foreach (var address in new[] { TestData.NewEmail(), unconfirmed.Email, confirmed.Email })
        {
            var answers = new List<string> { await SignUpAsync(host, SignUpDetails.New(address)) };
            for (var request = 0; request < 5; request++)
            {
                answers.Add(await RequestAsync(host, address));
            }

            // Emails wait in one line, so after this one those requests have been dealt with.
            await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

            var withNewName = SignUpDetails.New(address);
            answers.Add(await SignUpAsync(host, withNewName));
            using var other = host.Connect();
            using var taken = await other.SignUpAsync(SignUpDetails.New() with { DisplayName = withNewName.DisplayName });
            await SignUpCalls.AssertInvalidAsync(taken, "displayName: taken");
            answers.Add(await taken.WholeAnswerAsync());
            seen.Add(answers);
        }

        Assert.Equal(seen[0], seen[1]);
        Assert.Equal(seen[0], seen[2]);
    }

    [Fact(DisplayName = "FR-010 a sign-up over the limit of an address changes nothing")]
    public async Task ASignUpOverTheLimitOfAnAddressChangesNothing()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();
        var third = SignUpDetails.New(address);
        var answers = new List<string>();
        foreach (var (details, number) in new[] { SignUpDetails.New(address), SignUpDetails.New(address), third }
            .Select((details, index) => (details, index + 1)))
        {
            answers.Add(await SignUpAsync(host, details));
            await host.Mail.WaitForAsync(address, number);
        }

        var newest = (await host.Mail.ToAsync(address))[0];
        // Upper and lower case do not give the address a second limit.
        var fourth = SignUpDetails.New(address.ToUpperInvariant());

        var answer = await SignUpAsync(host, fourth);

        Assert.Equal(answers[0], answer);
        // The link and the password of the third sign-up still work.
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(newest.TokenFor(AccountRequests.ConfirmEmailPage), third.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        // The name of the fourth was not taken.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New() with { DisplayName = fourth.DisplayName });
        await host.DisposeAsync();
        Assert.Equal(3, (await host.Mail.ToAsync(address)).Count);
    }

    [Fact(DisplayName = "FR-010 sign-ups with one address at the same moment send at most 3 emails")]
    public async Task SignUpsAtTheSameMomentCannotPassTheLimitOfAnAddress()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SignUpAsync(host, SignUpDetails.New(address))));

        await host.DisposeAsync();
        Assert.Equal(3, (await host.Mail.ToAsync(address)).Count);
    }

    // Security records

    [Theory(DisplayName = "FR-020 a limit for one connection is recorded once in its window, and again in the next")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task AConnectionLimitIsRecordedOnceForEachWindow(Kind kind)
    {
        await using var host = await services.StartHostAsync(Limit(kind, "2"));
        using var client = host.Connect("192.0.2.50");
        await AssertAcceptedAsync(client, kind, 2);
        Assert.Empty(await host.LimitRecordsAsync());
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        await AssertRefusedAsync(client, kind, 3);
        var after = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1);

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal("192.0.2.50", record.IpAddress);
        Assert.Null(record.AccountId);
        Assert.InRange(record.At, before, after);

        host.Clock.Advance(TimeSpan.FromMinutes(30));
        await AssertRefusedAsync(client, kind, 1);
        Assert.Single(await host.LimitRecordsAsync());

        host.Clock.Advance(TimeSpan.FromMinutes(31));
        await AssertAcceptedAsync(client, kind, 2);
        Assert.Single(await host.LimitRecordsAsync());
        await AssertRefusedAsync(client, kind, 3);

        Assert.Equal(2, (await host.LimitRecordsAsync()).Count);
    }

    [Theory(DisplayName = "FR-020 a limit of emails to one address is recorded once in its window, and again in the next")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task AnAddressLimitIsRecordedOnceForEachWindow(Kind kind)
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1" });
        var details = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(details);
        var emails = 1;
        if (kind == Kind.ConfirmationEmail)
        {
            // The one request within the limit.
            await RequestAsync(host, details.Email);
            await host.Mail.WaitForAsync(details.Email, ++emails);
        }

        Assert.Empty(await host.LimitRecordsAsync());

        await SendToAsync(host, kind, details, "192.0.2.71");
        await host.WaitForSecurityRecordsAsync(all => all.Any(record => record.Type == "limitReached"));
        await SendToAsync(host, kind, details, "192.0.2.72");
        // Emails wait in one line, so after this one those requests have been dealt with.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal("192.0.2.71", record.IpAddress);

        host.Clock.Advance(Window + TimeSpan.FromMinutes(1));
        await SendToAsync(host, kind, details);
        await host.Mail.WaitForAsync(details.Email, ++emails);
        await SendToAsync(host, kind, details, "192.0.2.73");
        await SendToAsync(host, kind, details, "192.0.2.74");
        await host.DisposeAsync();

        Assert.Equal(
            ["192.0.2.71", "192.0.2.73"],
            (await host.LimitRecordsAsync()).Select(one => one.IpAddress));
        Assert.Equal(emails, (await host.Mail.ToAsync(details.Email)).Count);
    }

    [Fact(DisplayName = "FR-020 a sign-up is recorded with its time, address and account")]
    public async Task ASignUpIsRecorded()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var before = host.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        using var client = host.Connect("192.0.2.80");

        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await host.Mail.WaitForAsync(details.Email);

        var record = Assert.Single(await host.SecurityRecordsAsync());
        Assert.Equal("signedUp", record.Type);
        Assert.Equal("192.0.2.80", record.IpAddress);
        Assert.NotNull(record.AccountId);
        Assert.InRange(record.At, before, host.Clock.GetUtcNow().UtcDateTime.AddSeconds(1));
    }

    [Fact(DisplayName = "FR-020 security records contain no password, link or typed email address")]
    public async Task RecordsHoldNoSecretsAndNoAddresses()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_EMAIL_REQUESTS"] = "1",
            ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1",
        });
        var details = SignUpDetails.New();
        var token = (await host.SignUpAndWaitForEmailAsync(details)).TokenFor(AccountRequests.ConfirmEmailPage);
        var wrongPassword = $"wrong-{Guid.NewGuid():N}";
        var unknown = TestData.NewEmail();
        using var client = host.Connect();
        using var wrong = await client.ConfirmEmailAsync(token, wrongPassword);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using var confirmed = await client.ConfirmEmailAsync(token, details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        // Over the limit of the address, and then over that of the connection.
        using var again = await client.SignUpAsync(SignUpDetails.New(details.Email));
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        using var first = await client.RequestConfirmationEmailAsync(unknown);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        using var refused = await client.RequestConfirmationEmailAsync(unknown);
        await refused.AssertTooManyRequestsAsync();
        await host.DisposeAsync();

        var records = await host.SecurityRecordsAsync();

        var types = records.Select(record => record.Type).ToArray();
        Assert.Contains("signedUp", types);
        Assert.Contains("loginFailed", types);
        Assert.Contains("emailConfirmed", types);
        Assert.Equal(2, types.Count(type => type == "limitReached"));
        var text = string.Join('\n', records.Select(record => record.Text));
        foreach (var secret in new[] { details.Password, wrongPassword, token, details.Email, unknown, "/confirm-email" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "FR-020 security records are deleted after 90 days and not before")]
    public async Task RecordsAreDeletedAfter90Days()
    {
        await using var host = await services.StartHostAsync();
        await SignUpFromAsync(host, "192.0.2.91");
        host.Clock.Advance(TimeSpan.FromHours(2));
        await SignUpFromAsync(host, "192.0.2.92");
        Assert.Equal(2, (await host.SecurityRecordsAsync()).Count);

        // The first is now 90 days and 1 hour old, the second 89 days and 23 hours.
        host.Clock.Advance(TimeSpan.FromDays(90) - TimeSpan.FromHours(1));

        var records = await host.WaitForSecurityRecordsAsync(
            all => all.All(record => record.IpAddress != "192.0.2.91"));
        Assert.Equal("192.0.2.92", Assert.Single(records).IpAddress);
    }

    private static Dictionary<string, string> Limit(Kind kind, string value) =>
        new() { [kind == Kind.SignUp ? "LIMIT_SIGN_UPS" : "LIMIT_EMAIL_REQUESTS"] = value };

    /// <summary>A valid request of this kind, each time for another address.</summary>
    private static Task<HttpResponseMessage> SendAsync(HttpClient client, Kind kind) =>
        kind == Kind.SignUp
            ? client.SignUpAsync(SignUpDetails.New())
            : client.RequestConfirmationEmailAsync(TestData.NewEmail());

    private static async Task AssertAcceptedAsync(HttpClient client, Kind kind, int times)
    {
        for (var request = 1; request <= times; request++)
        {
            using var response = await SendAsync(client, kind);
            Assert.True(
                response.StatusCode == HttpStatusCode.Accepted,
                $"request {request} of {times} got {(int)response.StatusCode}, not 202");
        }
    }

    private static async Task AssertRefusedAsync(HttpClient client, Kind kind, int times)
    {
        for (var request = 0; request < times; request++)
        {
            using var response = await SendAsync(client, kind);
            await response.AssertTooManyRequestsAsync();
        }
    }

    private static async Task AssertAcceptedFromAsync(TestHost host, Kind kind, string remote, string? forwardedFor)
    {
        using var client = host.ConnectFrom(remote, forwardedFor);
        await AssertAcceptedAsync(client, kind, 1);
    }

    private static async Task AssertRefusedFromAsync(TestHost host, Kind kind, string remote, string? forwardedFor)
    {
        using var client = host.ConnectFrom(remote, forwardedFor);
        await AssertRefusedAsync(client, kind, 1);
    }

    /// <summary>Asks for a confirmation email, from a new connection unless one is named.</summary>
    private static async Task<string> RequestAsync(TestHost host, string email, string? connection = null)
    {
        using var client = host.Connect(connection);
        using var response = await client.RequestConfirmationEmailAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await response.WholeAnswerAsync();
    }

    /// <summary>
    /// Sends a request of this kind for this address, which leads to an email unless a limit of the
    /// address is reached. From a new connection unless one is named.
    /// </summary>
    private static Task<string> SendToAsync(TestHost host, Kind kind, SignUpDetails details, string? connection = null) =>
        kind == Kind.SignUp
            ? SignUpAsync(host, details, connection)
            : RequestAsync(host, details.Email, connection);

    /// <summary>
    /// Signs up, expects the usual answer and returns all of it. From a new connection unless one is
    /// named.
    /// </summary>
    private static async Task<string> SignUpAsync(TestHost host, SignUpDetails details, string? connection = null)
    {
        using var client = host.Connect(connection);
        using var response = await client.SignUpAsync(details);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await response.WholeAnswerAsync();
    }

    private static async Task SignUpFromAsync(TestHost host, string connection)
    {
        using var client = host.Connect(connection);
        using var response = await client.SignUpAsync(SignUpDetails.New());
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }
}

/// <summary>Tests that measure time run alone, so that other tests do not slow them down.</summary>
[CollectionDefinition(nameof(Timing), DisableParallelization = true)]
public sealed class Timing;

[Collection(nameof(Timing))]
[Trait("Needs", "Docker")]
public class EmailTimeTests(TestServices services)
{
    [Fact(DisplayName = "SC-003 95% of emails reach the mail server within 30 seconds")]
    public async Task EmailsAreHandedOverWithin30Seconds()
    {
        // As many as the players of SC-002, and then a second email for each.
        const int Players = 50;
        await using var host = await services.StartHostAsync();
        var players = Enumerable.Range(0, Players).Select(_ => SignUpDetails.New()).ToArray();

        var signUps = await MeasureAsync(host, players, 1, (client, player) => client.SignUpAsync(player));
        var requests = await MeasureAsync(
            host, players, 2, (client, player) => client.RequestConfirmationEmailAsync(player.Email));

        var inTime = signUps.Concat(requests).Count(time => time <= TimeSpan.FromSeconds(30));
        Assert.True(inTime >= Players * 2 * 95 / 100, $"only {inTime} of {Players * 2} emails arrived within 30 seconds");
    }

    /// <summary>
    /// Sends one request for each player at the same moment, each from its own connection, and
    /// returns how long each email took from then. One that did not arrive in time takes forever.
    /// </summary>
    private static async Task<IReadOnlyCollection<TimeSpan>> MeasureAsync(
        TestHost host,
        SignUpDetails[] players,
        int emails,
        Func<HttpClient, SignUpDetails, Task<HttpResponseMessage>> send)
    {
        var times = new ConcurrentDictionary<string, TimeSpan>();
        var waited = Stopwatch.StartNew();
        var sending = Task.WhenAll(players.Select(async player =>
        {
            using var client = host.Connect();
            using var response = await send(client, player);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        }));

        while (times.Count < players.Length && waited.Elapsed < TimeSpan.FromSeconds(35))
        {
            foreach (var player in players.Where(player => !times.ContainsKey(player.Email)))
            {
                if ((await host.Mail.ToAsync(player.Email)).Count >= emails)
                {
                    times[player.Email] = waited.Elapsed;
                }
            }

            if (sending.IsFaulted)
            {
                break;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }

        await sending;
        return [.. players.Select(player => times.GetValueOrDefault(player.Email, TimeSpan.MaxValue))];
    }
}
