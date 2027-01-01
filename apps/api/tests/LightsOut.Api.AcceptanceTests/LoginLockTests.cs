using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LightsOut.Api.AcceptanceTests.Support;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// US2-AS3 and US2-AS7: the login lock of <c>logIn</c>, its limit for one connection and what both
/// record (FR-004, FR-009, FR-010, FR-011, FR-020 and SC-004). The sessions of a login are in
/// SessionTests, and the lock of the confirmation page alone is in ConfirmEmailTests.
/// </summary>
[Trait("Needs", "Docker")]
public class LoginLockTests(TestServices services)
{
    private const string WrongPassword = "not-the-password-of-sign-up";

    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);

    // The same answer for every address

    [Fact(DisplayName = "US2-AS3 US2-AS7 SC-004 wrong details and the lock answer the same with and without an account")]
    public async Task US2AS3US2AS7SC004EveryAddressGetsTheSameAnswersBeforeAndDuringTheLock()
    {
        await using var host = await services.StartHostAsync();
        var confirmed = await host.ConfirmedPlayerAsync();
        var unconfirmed = (await UnconfirmedAsync(host)).Details;
        var unconfirmedWithRightPassword = (await UnconfirmedAsync(host)).Details;
        var unknown = TestData.NewEmail();
        (string Email, string Password)[] attempts =
        [
            (unknown, WrongPassword),
            (confirmed.Email, WrongPassword),
            (unconfirmed.Email, WrongPassword),
            (unconfirmedWithRightPassword.Email, unconfirmedWithRightPassword.Password),
        ];

        // Each of the 5 failed attempts.
        var wrong = new List<string>();
        var sinceFirstLock = Stopwatch.StartNew();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            foreach (var (email, password) in attempts)
            {
                using var response = await LogInAsync(host, email, password);
                await AssertWrongDetailsAsync(response);
                wrong.Add(await response.WholeAnswerAsync());
            }
        }

        Assert.All(wrong, answer => Assert.Equal(wrong[0], answer));

        // Locked, also for the right password of the confirmed account. The time to wait is that of
        // the lock, which started at almost the same moment for every address.
        var locked = new List<string>();
        foreach (var (email, password) in attempts.Append((confirmed.Email, confirmed.Password)))
        {
            using var response = await LogInAsync(host, email, password);
            var seconds = await response.AssertLockedAsync();
            Assert.InRange(seconds, 900 - (int)sinceFirstLock.Elapsed.TotalSeconds - 1, 900);
            locked.Add(WithoutTheWait(await response.WholeAnswerAsync()));
        }

        Assert.All(locked, answer => Assert.Equal(locked[0], answer));

        // Later, every address has the same time left.
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        foreach (var (email, password) in attempts)
        {
            using var response = await LogInAsync(host, email, password);
            var seconds = await response.AssertLockedAsync();
            Assert.InRange(seconds, 300 - (int)sinceFirstLock.Elapsed.TotalSeconds - 1, 300);
        }
    }

    // Unconfirmed accounts

    [Fact(DisplayName = "FR-009 confirming an address with the right password forgets the failed logins")]
    public async Task FR009ConfirmingForgetsTheFailedLogins()
    {
        await using var host = await services.StartHostAsync();
        var player = await UnconfirmedAsync(host);
        await FailAsync(host, player.Details.Email, 4, player.Details.Password);
        using var client = host.Connect();
        using var confirmation = await client.ConfirmEmailAsync(player.Token, player.Details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmation.StatusCode);

        await FailAsync(host, player.Details.Email, 4);

        using var right = await LogInAsync(host, player.Details.Email, player.Details.Password);
        AssertLoggedIn(right);
    }

    // What locks

    [Fact(DisplayName = "US2-AS7 failures of confirming and of logging in count together")]
    public async Task US2AS7FailuresOfConfirmingAndLoggingInCountTogether()
    {
        await using var host = await services.StartHostAsync();
        var player = await UnconfirmedAsync(host);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var client = host.Connect();
            using var response = await client.ConfirmEmailAsync(player.Token, WrongPassword);
            await response.AssertErrorAsync(400, "wrong_password");
        }

        await FailAsync(host, player.Details.Email, 2);

        using var login = await LogInAsync(host, player.Details.Email, player.Details.Password);
        await login.AssertLockedAsync();
        using var other = host.Connect();
        using var confirmation = await other.ConfirmEmailAsync(player.Token, player.Details.Password);
        await confirmation.AssertLockedAsync();
    }

    [Fact(DisplayName = "US2-AS7 the lock is for one address, in upper or lower case and with spaces around it")]
    public async Task US2AS7UpperAndLowerCaseDoNotMakeANewAddress()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        var other = await host.ConfirmedPlayerAsync();
        var email = player.Email;
        string[] spellings =
        [
            email, email.ToUpperInvariant(), char.ToUpperInvariant(email[0]) + email[1..], $" {email} ",
            email.Replace("@test", "@TEST", StringComparison.Ordinal),
        ];
        foreach (var spelling in spellings)
        {
            using var response = await LogInAsync(host, spelling, WrongPassword);
            await AssertWrongDetailsAsync(response);
        }

        foreach (var spelling in spellings)
        {
            using var response = await LogInAsync(host, spelling, player.Password);
            await response.AssertLockedAsync();
        }

        using var another = await LogInAsync(host, other.Email, other.Password);
        AssertLoggedIn(another);
    }

    [Fact(DisplayName = "FR-009 a login with the right password forgets the failed attempts")]
    public async Task FR009TheRightPasswordForgetsTheAttempts()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        for (var round = 0; round < 2; round++)
        {
            await FailAsync(host, player.Email, 4);

            using var right = await LogInAsync(host, player.Email, player.Password);

            AssertLoggedIn(right);
            Assert.Equal(0, await host.CountRowsAsync("LoginAttempts"));
        }

        Assert.DoesNotContain(await host.SecurityRecordsAsync(), one => one.Type == "loginLocked");
    }

    // The 15 minutes

    [Fact(DisplayName = "US2-AS7 the lock ends after 15 minutes, and refused attempts do not make it longer")]
    public async Task US2AS7TheLockEndsAfter15Minutes()
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        await FailAsync(host, player.Email, 5);
        host.Clock.Advance(LockTime - TimeSpan.FromSeconds(30));

        using var early = await LogInAsync(host, player.Email, player.Password);
        var seconds = await early.AssertLockedAsync();
        Assert.InRange(seconds, 1, 30);
        for (var again = 0; again < 6; again++)
        {
            using var more = await LogInAsync(host, player.Email, WrongPassword);
            Assert.InRange(await more.AssertLockedAsync(), 1, seconds);
        }

        host.Clock.Advance(TimeSpan.FromSeconds(seconds));

        // 5 new attempts, of which the last can be the right one.
        await FailAsync(host, player.Email, 4);
        using var last = await LogInAsync(host, player.Email, player.Password);
        AssertLoggedIn(last);
    }

    [Theory(DisplayName = "US2-AS7 only 5 failures within 15 minutes lock")]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public async Task US2AS7Only5FailuresWithin15MinutesLock(int minutesLater, bool locks)
    {
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        await FailAsync(host, player.Email, 4);
        host.Clock.Advance(TimeSpan.FromMinutes(minutesLater));
        await FailAsync(host, player.Email, 1);

        using var right = await LogInAsync(host, player.Email, player.Password);

        if (locks)
        {
            await right.AssertLockedAsync();
        }
        else
        {
            AssertLoggedIn(right);
        }
    }

    // Many at the same moment

    [Theory(DisplayName = "US2-AS7 of many wrong passwords at the same moment only 5 are checked")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task US2AS7Only5OfManyPasswordsAtTheSameMomentAreChecked(bool withAccount)
    {
        await using var host = await services.StartHostAsync();
        var email = withAccount ? (await host.ConfirmedPlayerAsync()).Email : TestData.NewEmail();

        var answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => LogInAsync(host, email, WrongPassword)));

        Assert.Equal(5, answers.Count(answer => answer.StatusCode == HttpStatusCode.Unauthorized));
        foreach (var answer in answers)
        {
            using (answer)
            {
                if (answer.StatusCode == HttpStatusCode.Unauthorized)
                {
                    await AssertWrongDetailsAsync(answer);
                }
                else
                {
                    await answer.AssertLockedAsync();
                }
            }
        }

        var records = await host.SecurityRecordsAsync();
        Assert.Equal(5, records.Count(one => one.Type == "loginFailed"));
        Assert.Single(records, one => one.Type == "loginLocked");
    }

    // The limit for one connection

    [Fact(DisplayName = "FR-010 the 31st login attempt from one connection in 15 minutes is refused")]
    public async Task FR010The31stAttemptFromOneConnectionIsRefused()
    {
        const string Address = "192.0.2.77";
        await using var host = await services.StartHostAsync();
        var player = await host.ConfirmedPlayerAsync();
        using var busy = host.Connect(Address);
        for (var attempt = 0; attempt < 30; attempt++)
        {
            using var response = await busy.LogInAsync(TestData.NewEmail(), WrongPassword);
            await AssertWrongDetailsAsync(response);
        }

        // More wrong passwords than the lock allows, which must not count towards it.
        for (var more = 0; more < 6; more++)
        {
            using var refused = await busy.LogInAsync(player.Email, WrongPassword);
            Assert.InRange(await refused.AssertTooManyRequestsAsync(), 1, 900);
            Assert.False(refused.Headers.Contains("Set-Cookie"), "a refused login sets a cookie");
        }

        var record = Assert.Single(await host.LimitRecordsAsync());
        Assert.Equal(Address, record.IpAddress);
        Assert.Null(record.AccountId);
        using var other = await LogInAsync(host, player.Email, player.Password);
        AssertLoggedIn(other);
        host.Clock.Advance(LockTime);
        using var later = await busy.LogInAsync(player.Email, player.Password);
        AssertLoggedIn(later);
    }

    [Fact(DisplayName = "FR-010 logins and confirmations count towards one limit of a connection, which can be changed")]
    public async Task FR010LoginsAndConfirmationsCountTogether()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string> { ["LIMIT_LOGINS"] = "4" });
        var player = await host.ConfirmedPlayerAsync();
        var other = await UnconfirmedAsync(host);
        using var busy = host.Connect();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var confirmation = await busy.ConfirmEmailAsync(other.Token, WrongPassword);
            await confirmation.AssertErrorAsync(400, "wrong_password");
        }

        // A right password counts too.
        using var right = await busy.LogInAsync(player.Email, player.Password);
        AssertLoggedIn(right);
        using var wrong = await busy.LogInAsync(TestData.NewEmail(), WrongPassword);
        await AssertWrongDetailsAsync(wrong);

        using var login = await busy.LogInAsync(player.Email, player.Password);
        await login.AssertTooManyRequestsAsync();
        using var confirming = await busy.ConfirmEmailAsync(other.Token, other.Details.Password);
        await confirming.AssertTooManyRequestsAsync();
    }

    // Security records

    [Theory(DisplayName = "FR-020 failed logins and the lock are recorded, without the address that was typed")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FR020FailedLoginsAndTheLockAreRecorded(bool withAccount)
    {
        const string Address = "192.0.2.88";
        await using var host = await services.StartHostAsync();
        var player = withAccount ? await host.ConfirmedPlayerAsync() : SignUpDetails.New();
        var id = withAccount ? await host.AccountIdAsync(player) : (Guid?)null;
        var before = (await host.SecurityRecordsAsync()).Count;
        using var client = host.Connect(Address);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.LogInAsync(player.Email, WrongPassword);
            await AssertWrongDetailsAsync(response);
        }

        // Refused during the lock, so they add nothing.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await client.LogInAsync(player.Email, WrongPassword);
            await response.AssertLockedAsync();
        }

        var records = (await host.SecurityRecordsAsync()).Skip(before).ToList();
        Assert.Equal(
            [.. Enumerable.Repeat("loginFailed", 5), "loginLocked"],
            records.Select(one => one.Type).Order(StringComparer.Ordinal));
        Assert.All(records, record =>
        {
            Assert.Equal(Address, record.IpAddress);
            Assert.Equal(id, record.AccountId);
            Assert.DoesNotContain(player.Email, record.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(WrongPassword, record.Text, StringComparison.Ordinal);
        });
    }

    // Requests

    /// <summary>Every attempt comes from a new connection, so that no limit of a connection counts.</summary>
    private static Task<HttpResponseMessage> LogInAsync(TestHost host, string email, string password) =>
        host.LogInAsync(email, password);

    private static async Task FailAsync(TestHost host, string email, int times, string password = WrongPassword)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            using var response = await LogInAsync(host, email, password);
            await AssertWrongDetailsAsync(response);
        }
    }

    // Accounts

    private static async Task<(SignUpDetails Details, string Token)> UnconfirmedAsync(TestHost host)
    {
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        return (details, email.TokenFor(AccountRequests.ConfirmEmailPage));
    }

    // Answers

    private static void AssertLoggedIn(HttpResponseMessage response) =>
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

    private static Task<JsonElement> AssertWrongDetailsAsync(HttpResponseMessage response) =>
        response.AssertErrorAsync(401, "invalid_credentials");

    /// <summary>The whole answer with its time to wait replaced, which depends on the moment.</summary>
    private static string WithoutTheWait(string answer) =>
        Regex.Replace(answer, @"(Retry-After: |""retryAfter"":)\d+", "$1N");
}

/// <summary>SC-002. It measures time, so it runs alone.</summary>
[Collection(nameof(Timing))]
[Trait("Needs", "Docker")]
public class LoginTimeTests(TestServices services)
{
    [Fact(DisplayName = "SC-002 95% of 50 logins at the same moment from 50 connections are answered within 1 second")]
    public async Task SC002LoginsOf50PlayersAtTheSameMomentAreAnsweredWithin1Second()
    {
        const int Players = 50;
        var cancel = TestContext.Current.CancellationToken;
        await using var host = await services.StartHostAsync();
        // One more for the warm-up. Real Argon2id settings, as in production.
        var accounts = await Task.WhenAll(
            Enumerable.Range(0, Players + 1).Select(_ => host.ConfirmedPlayerAsync()));
        var clients = accounts.Select(_ => host.Connect()).ToArray();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<TimeSpan> MeasureAsync(int player)
        {
            var waited = Stopwatch.StartNew();
            using var response = await clients[player].PostAsJsonAsync(
                new Uri("/api/v1/sessions", UriKind.Relative),
                new { email = accounts[player].Email, password = accounts[player].Password, stayLoggedIn = false },
                cancel);
            var took = waited.Elapsed;
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            return took;
        }

        // The first login pays for compiling and for the first database connections.
        await MeasureAsync(Players);
        // One alone shows how fast this computer and the code are without the others.
        var alone = await MeasureAsync(Players);
        var logins = Enumerable.Range(0, Players)
            .Select(async player =>
            {
                await start.Task;
                return await MeasureAsync(player);
            })
            .ToArray();
        start.SetResult();
        var times = (await Task.WhenAll(logins)).Order().ToArray();
        foreach (var client in clients)
        {
            client.Dispose();
        }

        // The time from sending a request to its answer, inside one process, without a network or a
        // browser. So it is the share of the API and its database in what SC-002 allows.
        // How to read a failure: the last login should take about `alone x Players / processors`.
        // If one login alone is already slow, the computer is slow, or every login is. If alone is
        // fast and the slowest is far above that product, logins wait for each other in the code.
        var inTime = times.Count(time => time <= TimeSpan.FromSeconds(1));
        Assert.True(
            inTime * 100 >= Players * 95,
            $"only {inTime} of {Players} logins were answered within 1 second. "
            + $"Median {times[Players / 2].TotalMilliseconds:F0} ms, slowest {times[^1].TotalMilliseconds:F0} ms. "
            + $"One login alone took {alone.TotalMilliseconds:F0} ms, "
            + $"so {Players} of them on {Environment.ProcessorCount} processors need about "
            + $"{alone.TotalMilliseconds * Players / Environment.ProcessorCount:F0} ms.");
    }
}
