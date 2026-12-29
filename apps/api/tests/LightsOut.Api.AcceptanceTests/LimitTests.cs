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
    [InlineData(Kind.SignUp, "12", 12)]
    [InlineData(Kind.ConfirmationEmail, null, 10)]
    [InlineData(Kind.ConfirmationEmail, "2", 2)]
    [InlineData(Kind.ConfirmationEmail, "12", 12)]
    public async Task TheLimitForOneConnection(Kind kind, string? setting, int allowed)
    {
        await using var host = await services.StartHostAsync(
            setting is null ? null : Limit(kind, setting));
        using var client = host.Connect();

        await AssertAcceptedAsync(client, kind, allowed);

        using var refused = await SendAsync(client, kind);
        var seconds = await refused.AssertTooManyRequestsAsync();
        Assert.InRange(seconds, 3500, 3600);
    }

    [Theory(DisplayName = "FR-010 one connection at its limit does not affect another")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task OneConnectionDoesNotAffectAnother(Kind kind)
    {
        await using var host = await services.StartHostAsync(Limit(kind, "2"));
        using var busy = host.Connect();
        using var other = host.Connect();
        await AssertAcceptedAsync(busy, kind, 2);
        using var refused = await SendAsync(busy, kind);
        await refused.AssertTooManyRequestsAsync();

        await AssertAcceptedAsync(other, kind, 2);
    }

    [Fact(DisplayName = "FR-010 sign-ups and email requests are counted separately")]
    public async Task SignUpsAndEmailRequestsAreCountedSeparately()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_SIGN_UPS"] = "2",
            ["LIMIT_EMAIL_REQUESTS"] = "2",
        });
        using var one = host.Connect();
        using var other = host.Connect();

        await AssertAcceptedAsync(one, Kind.SignUp, 2);
        await AssertAcceptedAsync(one, Kind.ConfirmationEmail, 2);
        await AssertAcceptedAsync(other, Kind.ConfirmationEmail, 2);
        await AssertAcceptedAsync(other, Kind.SignUp, 2);
    }

    [Theory(DisplayName = "FR-010 retryAfter is the time until the next allowed request, and refused requests do not count")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task RetryAfterIsTheTimeUntilTheNextAllowedRequest(Kind kind)
    {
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

    [Theory(DisplayName = "FR-010 the window slides, so twice the limit never passes around its edge")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task TheWindowSlides(Kind kind)
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        await AssertAcceptedAsync(client, kind, 1);
        host.Clock.Advance(TimeSpan.FromMinutes(59));
        await AssertAcceptedAsync(client, kind, 9);
        host.Clock.Advance(TimeSpan.FromMinutes(2));

        // A window that starts again after an hour would let 10 through here.
        await AssertAcceptedAsync(client, kind, 1);
        using var refused = await SendAsync(client, kind);
        await refused.AssertTooManyRequestsAsync();
    }

    [Theory(DisplayName = "FR-010 after a whole window the full limit is allowed again")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task ANewWindowAllowsRequestsAgain(Kind kind)
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        await AssertAcceptedAsync(client, kind, 10);
        using var refused = await SendAsync(client, kind);
        await refused.AssertTooManyRequestsAsync();

        host.Clock.Advance(Window);

        await AssertAcceptedAsync(client, kind, 10);
    }

    [Theory(DisplayName = "FR-010 requests at the same moment cannot pass the limit together")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task RequestsAtTheSameMomentCannotPassTheLimit(Kind kind)
    {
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

    [Fact(DisplayName = "FR-010 a refused sign-up creates no account and sends no email")]
    public async Task ARefusedSignUpCreatesNothing()
    {
        await using var host = await services.StartHostAsync(Limit(Kind.SignUp, "1"));
        using var client = host.Connect();
        await AssertAcceptedAsync(client, Kind.SignUp, 1);
        var refusedDetails = SignUpDetails.New();

        using var refused = await client.SignUpAsync(refusedDetails);
        await refused.AssertTooManyRequestsAsync();

        // The name is still free.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New() with { DisplayName = refusedDetails.DisplayName });
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(refusedDetails.Email));
    }

    // The visitor's address

    [Theory(DisplayName = "FR-010 a caller from another computer cannot fake its address with X-Forwarded-For")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task ACallerFromAnotherComputerCannotFakeItsAddress(Kind kind)
    {
        // With a trusted network, which this caller is not in.
        var settings = Limit(kind, "2");
        settings["TRUSTED_NETWORK"] = "10.20.0.0/16";
        await using var host = await services.StartHostAsync(settings);

        await AssertAcceptedFromAsync(host, kind, "203.0.113.9", "192.0.2.1");
        await AssertAcceptedFromAsync(host, kind, "203.0.113.9", "192.0.2.2");
        await AssertRefusedFromAsync(host, kind, "203.0.113.9", "192.0.2.3");
        await AssertRefusedFromAsync(host, kind, "203.0.113.9", null);

        // Another computer is another connection, whatever it claims.
        await AssertAcceptedFromAsync(host, kind, "203.0.113.10", "192.0.2.1");
    }

    [Theory(DisplayName = "FR-010 a web server in TRUSTED_NETWORK tells the visitor's address")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task ATrustedNetworkTellsTheVisitorsAddress(Kind kind)
    {
        var settings = Limit(kind, "1");
        settings["TRUSTED_NETWORK"] = "10.20.0.0/16";
        await using var host = await services.StartHostAsync(settings);

        await AssertAcceptedFromAsync(host, kind, "10.20.3.4", "192.0.2.1");
        await AssertAcceptedFromAsync(host, kind, "10.20.3.4", "192.0.2.2");
        // The visitor counts, also through another server of that network.
        await AssertRefusedFromAsync(host, kind, "10.20.200.1", "192.0.2.1");
    }

    [Fact(DisplayName = "FR-010 without TRUSTED_NETWORK only this computer tells the visitor's address")]
    public async Task WithoutATrustedNetworkOnlyThisComputerIsTrusted()
    {
        await using var host = await services.StartHostAsync(Limit(Kind.ConfirmationEmail, "1"));

        await AssertAcceptedFromAsync(host, Kind.ConfirmationEmail, "10.20.3.4", "192.0.2.1");
        await AssertRefusedFromAsync(host, Kind.ConfirmationEmail, "10.20.3.4", "192.0.2.2");
        await AssertAcceptedFromAsync(host, Kind.ConfirmationEmail, "127.0.0.1", "192.0.2.3");
        await AssertAcceptedFromAsync(host, Kind.ConfirmationEmail, "127.0.0.1", "192.0.2.4");
        await AssertAcceptedFromAsync(host, Kind.ConfirmationEmail, "::1", "192.0.2.5");
        await AssertAcceptedFromAsync(host, Kind.ConfirmationEmail, "::1", "192.0.2.6");
    }

    [Theory(DisplayName = "FR-010 an IPv6 connection counts by its first 64 bits")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task AnIpv6ConnectionCountsByItsFirst64Bits(Kind kind)
    {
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
    }

    // A server that listens for IPv6 and IPv4 sees IPv4 visitors in this form. Their first 64 bits
    // are all the same.
    [Fact(DisplayName = "FR-010 IPv4 addresses written as IPv6 are separate connections")]
    public async Task Ipv4AddressesWrittenAsIpv6AreSeparateConnections()
    {
        await using var host = await services.StartHostAsync(Limit(Kind.ConfirmationEmail, "1"));
        using var one = host.Connect("::ffff:198.51.100.1");
        using var other = host.Connect("::ffff:198.51.100.2");

        await AssertAcceptedAsync(one, Kind.ConfirmationEmail, 1);
        await AssertAcceptedAsync(other, Kind.ConfirmationEmail, 1);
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

        var fourth = await RequestAsync(host, details.Email);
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

    [Fact(DisplayName = "FR-010 requests for a new link never use up the sign-ups of an address")]
    public async Task LinkRequestsDoNotUseUpSignUps()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();
        var third = SignUpDetails.New(address);
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New(address));
        for (var number = 2; number <= 4; number++)
        {
            await RequestAsync(host, address);
            await host.Mail.WaitForAsync(address, number);
        }

        // Over the limit of requests for a link.
        await RequestAsync(host, address);

        await SignUpAsync(host, SignUpDetails.New(address));
        await host.Mail.WaitForAsync(address, 5);
        await SignUpAsync(host, third);
        var newest = (await host.Mail.WaitForAsync(address, 6))[0];
        await SignUpAsync(host, SignUpDetails.New(address));

        // The third sign-up counted, and the fourth changed nothing.
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(newest.TokenFor(AccountRequests.ConfirmEmailPage), third.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        await host.DisposeAsync();
        Assert.Equal(6, (await host.Mail.ToAsync(address)).Count);
    }

    [Fact(DisplayName = "FR-010 sign-ups never use up the requests for a new link of an address")]
    public async Task SignUpsDoNotUseUpLinkRequests()
    {
        await using var host = await services.StartHostAsync();
        var address = TestData.NewEmail();
        var third = SignUpDetails.New(address);
        var number = 0;
        foreach (var details in new[] { SignUpDetails.New(address), SignUpDetails.New(address), third })
        {
            await SignUpAsync(host, details);
            await host.Mail.WaitForAsync(address, ++number);
        }

        // Over the limit of sign-ups.
        await SignUpAsync(host, SignUpDetails.New(address));

        while (number < 6)
        {
            await RequestAsync(host, address);
            await host.Mail.WaitForAsync(address, ++number);
        }

        var newest = (await host.Mail.ToAsync(address))[0];
        await RequestAsync(host, address);

        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(newest.TokenFor(AccountRequests.ConfirmEmailPage), third.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        await host.DisposeAsync();
        Assert.Equal(6, (await host.Mail.ToAsync(address)).Count);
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
        var fourth = SignUpDetails.New(address);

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

    [Theory(DisplayName = "FR-010 the limit of emails to one address can be changed, for sign-ups and for new links")]
    [InlineData(1)]
    [InlineData(5)]
    public async Task TheLimitOfEmailsToOneAddressCanBeChanged(int limit)
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = $"{limit}" });
        var details = SignUpDetails.New();
        var emails = 0;
        foreach (var kind in new[] { Kind.SignUp, Kind.ConfirmationEmail })
        {
            for (var request = 0; request < limit; request++)
            {
                await SendToAsync(host, kind, details);
                await host.Mail.WaitForAsync(details.Email, ++emails);
            }

            await SendToAsync(host, kind, details);
        }

        await host.DisposeAsync();
        Assert.Equal(2 * limit, (await host.Mail.ToAsync(details.Email)).Count);
    }

    [Theory(DisplayName = "FR-010 the window of an address slides")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task TheWindowOfAnAddressSlides(Kind kind)
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var emails = await PrepareAsync(host, kind, details);
        await SendToAsync(host, kind, details);
        await host.Mail.WaitForAsync(details.Email, emails + 1);
        host.Clock.Advance(TimeSpan.FromMinutes(59));
        await SendToAsync(host, kind, details);
        await host.Mail.WaitForAsync(details.Email, emails + 2);
        await SendToAsync(host, kind, details);
        await host.Mail.WaitForAsync(details.Email, emails + 3);
        host.Clock.Advance(TimeSpan.FromMinutes(2));

        // Only the first email has left the window.
        await SendToAsync(host, kind, details);
        await host.Mail.WaitForAsync(details.Email, emails + 4);
        await SendToAsync(host, kind, details);

        await host.DisposeAsync();
        Assert.Equal(emails + 4, (await host.Mail.ToAsync(details.Email)).Count);
    }

    [Theory(DisplayName = "FR-010 upper and lower case do not give an address a second limit")]
    [InlineData(Kind.SignUp)]
    [InlineData(Kind.ConfirmationEmail)]
    public async Task UpperAndLowerCaseShareOneLimit(Kind kind)
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var emails = await PrepareAsync(host, kind, details);
        var upper = details with { Email = details.Email.ToUpperInvariant() };
        foreach (var written in new[] { details, upper, details with { Email = $"P{details.Email[1..]}" } })
        {
            await SendToAsync(host, kind, written);
            await host.Mail.WaitForAsync(details.Email, ++emails);
        }

        await SendToAsync(host, kind, upper);

        await host.DisposeAsync();
        Assert.Equal(emails, (await host.Mail.ToAsync(details.Email)).Count);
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

    [Fact(DisplayName = "FR-010 requests for an address without an account do not use up its limit")]
    public async Task RequestsForAnAddressWithoutAnAccountDoNotCount()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        for (var request = 0; request < 5; request++)
        {
            await RequestAsync(host, details.Email);
        }

        // Emails wait in one line, so after this one those requests have been dealt with.
        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        await host.SignUpAndWaitForEmailAsync(details);
        await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 2);
        await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 3);
        await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 4);
    }

    [Fact(DisplayName = "FR-010 requests that lead to no email for a confirmed account do not count")]
    public async Task RequestsForAConfirmedAccountDoNotCount()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var email = await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(email.TokenFor(AccountRequests.ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        for (var request = 0; request < 5; request++)
        {
            await RequestAsync(host, details.Email);
        }

        await host.SignUpAndWaitForEmailAsync(SignUpDetails.New());

        // "You already have an account", which counts.
        await SignUpAsync(host, SignUpDetails.New(details.Email));
        await host.Mail.WaitForAsync(details.Email, 2);
        await SignUpAsync(host, SignUpDetails.New(details.Email));
        await host.Mail.WaitForAsync(details.Email, 3);
        await SignUpAsync(host, SignUpDetails.New(details.Email));

        await host.DisposeAsync();
        Assert.Equal(3, (await host.Mail.ToAsync(details.Email)).Count);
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

    [Fact(DisplayName = "FR-020 each connection and each limit gets its own limitReached record")]
    public async Task EachConnectionAndEachLimitHasItsOwnRecord()
    {
        await using var host = await services.StartHostAsync(new Dictionary<string, string>
        {
            ["LIMIT_SIGN_UPS"] = "1",
            ["LIMIT_EMAIL_REQUESTS"] = "1",
        });
        using var one = host.Connect("192.0.2.61");
        using var other = host.Connect("192.0.2.62");

        foreach (var (client, kind) in new[] { (one, Kind.SignUp), (one, Kind.ConfirmationEmail), (other, Kind.SignUp) })
        {
            await AssertAcceptedAsync(client, kind, 1);
            await AssertRefusedAsync(client, kind, 2);
        }

        Assert.Equal(
            ["192.0.2.61", "192.0.2.61", "192.0.2.62"],
            (await host.LimitRecordsAsync()).Select(record => record.IpAddress).Order(StringComparer.Ordinal));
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

    [Fact(DisplayName = "FR-020 the limits of sign-ups and of new links of one address are recorded each")]
    public async Task EachLimitOfAnAddressHasItsOwnRecord()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "1" });
        var details = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(details);
        await RequestAsync(host, details.Email);
        await host.Mail.WaitForAsync(details.Email, 2);

        await SendToAsync(host, Kind.SignUp, details, "192.0.2.75");
        await host.WaitForSecurityRecordsAsync(all => all.Any(record => record.Type == "limitReached"));
        await SendToAsync(host, Kind.ConfirmationEmail, details, "192.0.2.76");
        await host.DisposeAsync();

        Assert.Equal(
            ["192.0.2.75", "192.0.2.76"],
            (await host.LimitRecordsAsync()).Select(record => record.IpAddress));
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
    /// Makes the account that a request for a link needs. Returns the number of emails that the
    /// address has got so far.
    /// </summary>
    private static async Task<int> PrepareAsync(TestHost host, Kind kind, SignUpDetails details)
    {
        if (kind == Kind.SignUp)
        {
            return 0;
        }

        await host.SignUpAndWaitForEmailAsync(details);
        return 1;
    }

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
