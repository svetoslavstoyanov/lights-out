using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// signUp of specs/002-accounts/contracts/openapi.yaml: what happens to the account and its email.
/// The rules of the fields are in SignUpFieldTests below, and the limits of FR-010 in LimitTests.
/// </summary>
[Trait("Needs", "Docker")]
public class SignUpTests(TestServices services)
{
    private static readonly TimeSpan UnconfirmedLifetime = TimeSpan.FromDays(7);

    private static readonly Address[] Addresses = [Address.New, Address.Unconfirmed, Address.Confirmed];

    // For the tests of one address that need more sign-ups than its limit of emails allows.
    private static readonly Dictionary<string, string> ManyEmails = new() { ["LIMIT_OTHER_EMAILS_PER_ADDRESS"] = "100" };

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// What an email address has before a test starts. A stranger must not be able to tell these
    /// apart, so the tests of the reserved name run the same steps for each.
    /// </summary>
    private enum Address
    {
        New,
        Unconfirmed,
        Confirmed,
    }

    // US1-AS5

    // U+FFFE and U+FFFF are not characters. Text with U+FFFE cannot be stored, but that is the
    // visitor's mistake and not a failure of the service.
    [Theory(DisplayName = "US1-AS5 an email address with a code point that is not a character is answered, not an internal error")]
    [InlineData("/api/v1/accounts")]
    [InlineData("/api/v1/confirmation-emails")]
    [InlineData("/api/v1/password-reset-emails")]
    [InlineData("/api/v1/sessions")]
    public async Task US1AS5AnAddressWithANoncharacterIsNoInternalError(string path)
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        var details = SignUpDetails.New($"a\uFFFE{TestData.NewEmail()}");

        using var response = path switch
        {
            "/api/v1/accounts" => await client.SignUpAsync(details),
            "/api/v1/confirmation-emails" => await client.RequestConfirmationEmailAsync(details.Email),
            "/api/v1/password-reset-emails" => await client.RequestPasswordResetEmailAsync(details.Email),
            _ => await client.PostAsJsonAsync(
                new Uri(path, UriKind.Relative),
                new { email = details.Email, password = details.Password, stayLoggedIn = false },
                Cancel),
        };

        var body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True((int)response.StatusCode < 500, $"{path} answered {(int)response.StatusCode}: {body}");
    }

    // US1-AS1

    [Fact(DisplayName = "US1AS1 valid details store an unconfirmed account and send a confirmation email with a link")]
    public async Task US1AS1ValidDetailsGetAConfirmationEmail()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        // Spaces around the address are removed, and a language that the game does not have is English.
        var request = SignUpCalls.Request(details);
        request["email"] = $"  {details.Email}  ";
        request["language"] = "xx";
        using var client = host.Connect();
        var before = host.Clock.GetUtcNow().AddSeconds(-1);

        using var response = await client.PostSignUpAsync(request);

        await SignUpCalls.AssertAcceptedAsync(response);
        var after = host.Clock.GetUtcNow().AddSeconds(1);
        var email = Assert.Single(await host.Mail.WaitForAsync(details.Email));
        Assert.StartsWith(TestHost.WebUrl + "/", email.LinkTo(AccountRequests.ConfirmEmailPage).AbsoluteUri, StringComparison.Ordinal);
        Assert.NotEmpty(email.TokenFor(AccountRequests.ConfirmEmailPage));
        var account = Assert.Single(await AccountsAsync(host, details.Email));
        Assert.Equal(details.Email, account.FieldText("Email"));
        Assert.Equal(details.DisplayName, account.FieldText("UserName"));
        Assert.Equal("en", account.FieldText("Language"));
        Assert.False(account.GetProperty("EmailConfirmed").GetBoolean());
        Assert.Equal(Terms.Version, account.FieldText("TermsVersion"));
        Assert.Equal(Terms.PrivacyVersion, account.FieldText("PrivacyVersion"));
        Assert.InRange(account.FieldTime("TermsAcceptedAt"), before, after);
        Assert.InRange(account.FieldTime("SignedUpAt"), before, after);
    }

    [Fact(DisplayName = "US1AS1 the password is not stored readable")]
    public async Task US1AS1ThePasswordIsNotStoredReadable()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();

        await SignUpAsync(host, details);

        var account = Assert.Single(await AccountsAsync(host, details.Email));
        var row = account.GetRawText();
        Assert.DoesNotContain(details.Password, row, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(details.Password)), row, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexString(Encoding.UTF8.GetBytes(details.Password)), row, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(account.FieldText("PasswordHash"));
    }

    [Fact(DisplayName = "US1AS1 spaces at both ends of a password are part of it")]
    public async Task US1AS1SpacesAtTheEndsArePartOfThePassword()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        details = details with { Password = $"  {details.Password}  " };
        var token = (await host.SignUpAndWaitForEmailAsync(details)).TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();

        using var trimmed = await client.ConfirmEmailAsync(token, details.Password.Trim());
        using var exact = await client.ConfirmEmailAsync(token, details.Password);

        Assert.Equal(HttpStatusCode.BadRequest, trimmed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, exact.StatusCode);
    }

    // US1-AS3

    [Fact(DisplayName = "US1AS3 signing up with a confirmed address is accepted, changes nothing and tells the owner by email")]
    public async Task US1AS3AConfirmedAccountDoesNotChangeAndItsOwnerIsTold()
    {
        await using var host = await services.StartHostAsync();
        var owner = SignUpDetails.New();
        await host.ConfirmedPlayerAsync(owner);
        var stored = Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText();
        host.Clock.Advance(TimeSpan.FromDays(1));
        using var client = host.Connect();

        using var response = await client.SignUpAsync(SignUpDetails.New(owner.Email.ToUpperInvariant()));

        await SignUpCalls.AssertAcceptedAsync(response);
        var notice = (await host.Mail.WaitForAsync(owner.Email, 2))[0];
        Assert.DoesNotContain(notice.Links, link => link.AbsolutePath == AccountRequests.ConfirmEmailPage);
        Assert.StartsWith(TestHost.WebUrl + "/", notice.LinkTo("/log-in").AbsoluteUri, StringComparison.Ordinal);
        Assert.StartsWith(TestHost.WebUrl + "/", notice.LinkTo("/forgot-password").AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(stored, Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText());
    }

    // US1-AS6

    [Fact(DisplayName = "US1AS6 after signing up again the new details are stored, the older link is replaced and only the new password confirms")]
    public async Task US1AS6OlderLinksStopWorking()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        var oldToken = (await host.SignUpAndWaitForEmailAsync(first)).TokenFor(AccountRequests.ConfirmEmailPage);
        var second = SignUpDetails.New(first.Email);
        await SignUpAsync(host, second);
        var newToken = (await host.Mail.WaitForAsync(first.Email, 2))[0].TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();

        Assert.Equal(second.DisplayName, Assert.Single(await AccountsAsync(host, first.Email)).FieldText("UserName"));
        Assert.Equal("replaced", await host.LinkStateAsync(oldToken, "confirmEmail"));
        using var withOldLink = await client.ConfirmEmailAsync(oldToken, second.Password);
        await withOldLink.AssertErrorAsync(400, "link_replaced");
        using var withOldPassword = await client.ConfirmEmailAsync(newToken, first.Password);
        await withOldPassword.AssertErrorAsync(400, "wrong_password");
        using var confirmed = await client.ConfirmEmailAsync(newToken, second.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    [Fact(DisplayName = "US1AS6 sign-ups with one address at the same moment make one account")]
    public async Task US1AS6SignUpsAtTheSameMomentMakeOneAccount()
    {
        await using var host = await services.StartHostAsync();

        for (var round = 0; round < 3; round++)
        {
            var address = TestData.NewEmail();

            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => SignUpAsync(host, SignUpDetails.New(address))));

            Assert.Single(await AccountsAsync(host, address));
        }
    }

    // SC-004

    [Fact(DisplayName = "US1AS3 US1AS6 SC-004 a new, an unconfirmed and a confirmed address get the same whole answer")]
    public async Task SC004EveryAddressGetsTheSameAnswer()
    {
        await using var host = await services.StartHostAsync();
        var unconfirmed = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(unconfirmed);
        var confirmed = SignUpDetails.New();
        await host.ConfirmedPlayerAsync(confirmed);

        var forNew = await SignUpAsync(host, SignUpDetails.New());
        var forUnconfirmed = await SignUpAsync(host, SignUpDetails.New(unconfirmed.Email));
        var forConfirmed = await SignUpAsync(host, SignUpDetails.New(confirmed.Email));
        var forOtherCase = await SignUpAsync(host, SignUpDetails.New(confirmed.Email.ToUpperInvariant()));

        Assert.Equal(forNew, forUnconfirmed);
        Assert.Equal(forNew, forConfirmed);
        Assert.Equal(forNew, forOtherCase);
    }

    [Fact(DisplayName = "US1AS5 SC-004 a taken name gets the same answer for a new, an unconfirmed and a confirmed address")]
    public async Task SC004ATakenNameGetsTheSameAnswerForEveryAddress()
    {
        await using var host = await services.StartHostAsync();
        var holder = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(holder);
        var unconfirmed = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(unconfirmed);
        var confirmed = SignUpDetails.New();
        await host.ConfirmedPlayerAsync(confirmed);
        var answers = new List<string>();

        foreach (var address in new[] { TestData.NewEmail(), unconfirmed.Email, confirmed.Email })
        {
            using var client = host.Connect();
            using var response = await client.SignUpAsync(SignUpDetails.New(address) with { DisplayName = holder.DisplayName });
            await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
            answers.Add(await response.WholeAnswerAsync());
        }

        Assert.Single(answers.Distinct());
    }

    // taken

    [Fact(DisplayName = "US1AS5 the name of another account is taken, also when it is not confirmed and in another case")]
    public async Task US1AS5TheNameOfAnotherAccountIsTaken()
    {
        await using var host = await services.StartHostAsync();
        var holder = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(holder);
        // Lower case, because every name starts with a capital.
        var late = SignUpDetails.New() with { DisplayName = holder.DisplayName.ToLowerInvariant() };
        Assert.NotEqual(holder.DisplayName, late.DisplayName);
        using var client = host.Connect();

        using var response = await client.SignUpAsync(late);

        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
        Assert.Empty(await AccountsAsync(host, late.Email));
        // Whether a name is taken is checked after the other rules.
        var outdated = SignUpCalls.Request(late);
        outdated["termsVersion"] = "2000-01-01";
        using var other = await client.PostSignUpAsync(outdated);
        await SignUpCalls.AssertInvalidAsync(other, "termsVersion: outdated");
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(late.Email));
    }

    // FR-011: the reserved name

    [Fact(DisplayName = "US1AS3 FR-011 a name is held and freed in the same way for a new, an unconfirmed and a confirmed address")]
    public async Task FR011ANameIsHeldAndFreedTheSameWayForEveryAddress()
    {
        await using var host = await services.StartHostAsync(ManyEmails);
        var holder = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(holder);
        var answers = new Dictionary<Address, List<string>>();

        foreach (var kind in Addresses)
        {
            var address = await AddressAsync(host, kind);
            var stored = kind == Address.Confirmed ? await StoredAsync(host, address) : null;
            var (first, second, refused) = (NewName(), NewName(), NewName());
            answers[kind] =
            [
                // The name is taken for every other address, in any case of letters.
                await SignUpAsync(host, address, first),
                await TakenAsync(host, TestData.NewEmail(), first),
                await TakenAsync(host, TestData.NewEmail(), first.ToUpperInvariant()),
                // It is accepted again for the same address.
                await SignUpAsync(host, address, first),
                await SignUpAsync(host, address.ToUpperInvariant(), first.ToUpperInvariant()),
                // A refused sign-up reserves nothing and does not free the name held before it.
                await NotOldEnoughAsync(host, address, refused),
                await TakenAsync(host, address, holder.DisplayName),
                await TakenAsync(host, TestData.NewEmail(), first),
                await SignUpAsync(host, TestData.NewEmail(), refused),
                // A sign-up with another name frees it and holds the other one.
                await SignUpAsync(host, address, second),
                await SignUpAsync(host, TestData.NewEmail(), first),
                await TakenAsync(host, TestData.NewEmail(), second),
            ];

            if (stored is not null)
            {
                Assert.Equal(stored, await StoredAsync(host, address));
            }
        }

        Assert.Equal(answers[Address.New], answers[Address.Unconfirmed]);
        Assert.Equal(answers[Address.New], answers[Address.Confirmed]);
    }

    // The cleanup runs every hour (data-model.md, "Cleaning up"), so a name may stay taken for up
    // to an hour after its 7 days. A marker, reserved 10 minutes before the names that are tested,
    // shows that a cleanup has run just before their 7 days end.
    [Fact(DisplayName = "US1AS3 FR-011 FR-005 a name is held until 7 days after the latest sign-up, for every address")]
    public async Task FR011ANameIsHeldFor7DaysAfterTheLatestSignUp()
    {
        await using var host = await services.StartHostAsync();
        var marker = await AddressAsync(host, Address.Confirmed);
        // For each kind, one address that signs up and signs up again 3 days later.
        var signUps = new List<(string Address, string Name)>();
        foreach (var kind in Addresses)
        {
            signUps.Add((await AddressAsync(host, kind), NewName()));
        }

        // The address of the confirmed account is the last one.
        var confirmed = signUps[^1].Address;
        var stored = await StoredAsync(host, confirmed);
        var start = host.Clock.GetUtcNow();
        foreach (var (address, name) in signUps)
        {
            await SignUpAsync(host, address, name);
        }

        host.Clock.Advance(TimeSpan.FromDays(3));
        var markerName = NewName();
        await SignUpAsync(host, marker, markerName);
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        var latest = host.Clock.GetUtcNow();
        foreach (var (address, name) in signUps)
        {
            await SignUpAsync(host, address, name);
        }

        var takenAnswers = new List<string>();
        async Task AssertTakenAsync()
        {
            foreach (var (_, name) in signUps)
            {
                takenAnswers.Add(await TakenAsync(host, TestData.NewEmail(), name));
            }
        }

        // After the 7 days of the first sign-ups.
        AdvanceTo(host, start + UnconfirmedLifetime + TimeSpan.FromMinutes(1));
        await AssertTakenAsync();

        // Both sides of the end of the 7 days that started again.
        AdvanceTo(host, latest + UnconfirmedLifetime - TimeSpan.FromMinutes(5));
        await WaitUntilFreeAsync(host, markerName, moveTheClock: false);
        await AssertTakenAsync();
        AdvanceTo(host, latest + UnconfirmedLifetime + TimeSpan.FromMinutes(1));
        foreach (var (_, name) in signUps)
        {
            await WaitUntilFreeAsync(host, name);
        }

        Assert.Single(takenAnswers.Distinct());
        Assert.Equal(stored, await StoredAsync(host, confirmed));
    }

    [Fact(DisplayName = "FR-010 FR-011 a sign-up over the limit of an address reserves no name and holds none longer, for every address")]
    public async Task FR011ASignUpOverTheLimitOfAnAddressReservesNothing()
    {
        await using var host = await services.StartHostAsync();
        var marker = await AddressAsync(host, Address.Confirmed);
        var addresses = new Dictionary<Address, string>();
        foreach (var kind in Addresses)
        {
            addresses[kind] = await AddressAsync(host, kind);
        }

        // The emails of the setup leave the window of one hour, so every address starts with none.
        host.Clock.Advance(TimeSpan.FromMinutes(61));
        var start = host.Clock.GetUtcNow();
        var markerName = NewName();
        await SignUpAsync(host, marker, markerName);
        var held = new Dictionary<Address, string>();
        foreach (var (kind, address) in addresses)
        {
            held[kind] = NewName();
            await SignUpAsync(host, address, NewName());
            await SignUpAsync(host, address, NewName());
            await SignUpAsync(host, address, held[kind]);
        }

        host.Clock.Advance(TimeSpan.FromMinutes(50));
        var answers = new Dictionary<Address, List<string>>();
        foreach (var (kind, address) in addresses)
        {
            var overTheLimit = NewName();
            answers[kind] =
            [
                await SignUpAsync(host, address, held[kind]),
                await SignUpAsync(host, address, overTheLimit),
                await TakenAsync(host, TestData.NewEmail(), held[kind]),
                await SignUpAsync(host, TestData.NewEmail(), overTheLimit),
            ];
        }

        Assert.Equal(answers[Address.New], answers[Address.Unconfirmed]);
        Assert.Equal(answers[Address.New], answers[Address.Confirmed]);

        // 7 days after the last sign-up within the limit, and less than 7 days after the refused one.
        AdvanceTo(host, start + UnconfirmedLifetime + TimeSpan.FromMinutes(1));
        await WaitUntilFreeAsync(host, markerName, moveTheClock: false);
        foreach (var name in held.Values)
        {
            await WaitUntilFreeAsync(host, name, moveTheClock: false);
        }
    }

    [Fact(DisplayName = "US1AS5 FR-011 of the sign-ups for one name at the same moment only one succeeds, also with confirmed addresses")]
    public async Task FR011OnlyOneGetsANameAtTheSameMoment()
    {
        const int newOnes = 3;
        const int unconfirmedOnes = 2;
        const int confirmedOnes = 3;
        await using var host = await services.StartHostAsync(ManyEmails);
        var unconfirmed = new List<string>();
        for (var number = 0; number < unconfirmedOnes; number++)
        {
            unconfirmed.Add(await AddressAsync(host, Address.Unconfirmed));
        }

        var confirmed = new List<(string Address, string Stored)>();
        for (var number = 0; number < confirmedOnes; number++)
        {
            var address = await AddressAsync(host, Address.Confirmed);
            confirmed.Add((address, await StoredAsync(host, address)));
        }

        var takenAnswers = new List<string>();

        // Several rounds, because one round may happen to run one request after another.
        for (var round = 0; round < 5; round++)
        {
            var name = NewName();
            var addresses = Enumerable.Range(0, newOnes).Select(_ => TestData.NewEmail())
                .Concat(unconfirmed)
                .Concat(confirmed.Select(account => account.Address))
                .ToArray();

            var answers = await Task.WhenAll(addresses.Select(async (address, number) =>
            {
                using var client = host.Connect();
                var details = SignUpDetails.New(address) with
                {
                    DisplayName = number % 2 == 0 ? name : name.ToUpperInvariant(),
                };
                return (Address: address, Response: await client.SignUpAsync(details));
            }));

            Assert.Single(answers, answer => answer.Response.StatusCode == HttpStatusCode.Accepted);
            foreach (var (address, response) in answers)
            {
                using (response)
                {
                    if (response.StatusCode == HttpStatusCode.Accepted)
                    {
                        continue;
                    }

                    await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
                    takenAnswers.Add(await response.WholeAnswerAsync());
                    Assert.DoesNotContain(
                        await AccountsAsync(host, address),
                        account => string.Equals(account.FieldText("UserName"), name, StringComparison.OrdinalIgnoreCase));
                }
            }

            takenAnswers.Add(await TakenAsync(host, TestData.NewEmail(), name));
        }

        Assert.Single(takenAnswers.Distinct());
        foreach (var (address, stored) in confirmed)
        {
            Assert.Equal(stored, await StoredAsync(host, address));
        }
    }

    [Fact(DisplayName = "FR-011 sign-ups with one address at the same moment hold one name, for every address")]
    public async Task FR011SignUpsWithOneAddressAtTheSameMomentHoldOneName()
    {
        await using var host = await services.StartHostAsync(ManyEmails);

        foreach (var kind in Addresses)
        {
            var address = await AddressAsync(host, kind);
            // Several rounds, because one round may happen to run one request after another.
            for (var round = 0; round < 3; round++)
            {
                var names = Enumerable.Range(0, 8).Select(_ => NewName()).ToArray();

                await Task.WhenAll(names.Select(name => SignUpAsync(host, address, name)));

                var held = 0;
                foreach (var name in names)
                {
                    using var client = host.Connect();
                    using var response = await client.SignUpAsync(SignUpDetails.New() with { DisplayName = name });
                    if (response.StatusCode != HttpStatusCode.Accepted)
                    {
                        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
                        held++;
                    }
                }

                Assert.True(held == 1, $"{kind} address: {held} of {names.Length} names are held, not 1");
            }
        }
    }

    // US1-AS5

    [Fact(DisplayName = "US1AS5 a refused sign-up creates no account, sends no email and reserves no name")]
    public async Task US1AS5ARefusedSignUpCreatesNothing()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var request = SignUpCalls.Request(details);
        request["isAtLeast16"] = false;
        using var client = host.Connect();

        using var response = await client.PostSignUpAsync(request);

        await SignUpCalls.AssertInvalidAsync(response, "isAtLeast16: must_accept");
        Assert.Empty(await AccountsAsync(host, details.Email));
        await SignUpAsync(host, SignUpDetails.New() with { DisplayName = details.DisplayName });
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(details.Email));
    }

    // FR-010

    [Fact(DisplayName = "FR-010 a sign-up with a taken name counts towards the connection limit")]
    public async Task FR010ATakenNameCounts()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_SIGN_UPS"] = "2" });
        var holder = SignUpDetails.New();
        await SignUpAsync(host, holder);
        using var client = host.Connect();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var taken = await client.SignUpAsync(SignUpDetails.New() with { DisplayName = holder.DisplayName });
            await SignUpCalls.AssertInvalidAsync(taken, "displayName: taken");
        }

        using var refused = await client.SignUpAsync(SignUpDetails.New());

        await refused.AssertTooManyRequestsAsync();
    }

    /// <summary>Signs up from a new connection, expects the usual answer and returns all of it.</summary>
    private static async Task<string> SignUpAsync(TestHost host, SignUpDetails details)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(details);
        await SignUpCalls.AssertAcceptedAsync(response);
        return await response.WholeAnswerAsync();
    }

    /// <summary>Signs up with this address and name, from a new connection, as the method above does.</summary>
    private static Task<string> SignUpAsync(TestHost host, string email, string name) =>
        SignUpAsync(host, SignUpDetails.New(email) with { DisplayName = name });

    /// <summary>Signs up from a new connection, expects only "taken" and returns the whole answer.</summary>
    private static async Task<string> TakenAsync(TestHost host, string email, string name)
    {
        using var client = host.Connect();
        using var response = await client.SignUpAsync(SignUpDetails.New(email) with { DisplayName = name });
        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
        return await response.WholeAnswerAsync();
    }

    /// <summary>A sign-up that is refused by a rule of a field. Returns the whole answer.</summary>
    private static async Task<string> NotOldEnoughAsync(TestHost host, string email, string name)
    {
        var request = SignUpCalls.Request(SignUpDetails.New(email) with { DisplayName = name });
        request["isAtLeast16"] = false;
        using var client = host.Connect();
        using var response = await client.PostSignUpAsync(request);
        await SignUpCalls.AssertInvalidAsync(response, "isAtLeast16: must_accept");
        return await response.WholeAnswerAsync();
    }

    /// <summary>
    /// Waits, at most 30 seconds of real time, until another address can sign up with this name,
    /// which then has it. The cleanup runs every hour, so the clock can move on by hours meanwhile.
    /// Without that, only a cleanup that is already due can free the name.
    /// </summary>
    private static async Task WaitUntilFreeAsync(TestHost host, string name, bool moveTheClock = true)
    {
        var waited = Stopwatch.StartNew();
        var sinceHour = Stopwatch.StartNew();
        while (true)
        {
            using var client = host.Connect();
            using var response = await client.SignUpAsync(SignUpDetails.New() with { DisplayName = name });
            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                return;
            }

            await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "the name is still taken");
            if (moveTheClock && sinceHour.Elapsed > TimeSpan.FromSeconds(2))
            {
                host.Clock.Advance(TimeSpan.FromHours(1));
                sinceHour.Restart();
            }

            await Task.Delay(100, Cancel);
        }
    }

    private static void AdvanceTo(TestHost host, DateTimeOffset time) => host.Clock.Advance(time - host.Clock.GetUtcNow());

    private static string NewName() => SignUpDetails.New().DisplayName;

    /// <summary>A new address in this state. The emails of its setup have arrived.</summary>
    private static async Task<string> AddressAsync(TestHost host, Address kind)
    {
        var details = SignUpDetails.New();
        if (kind == Address.Unconfirmed)
        {
            await host.SignUpAndWaitForEmailAsync(details);
        }
        else if (kind == Address.Confirmed)
        {
            await host.ConfirmedPlayerAsync(details);
        }

        return details.Email;
    }

    /// <summary>The whole row of the one account with this address.</summary>
    private static async Task<string> StoredAsync(TestHost host, string email) =>
        Assert.Single(await AccountsAsync(host, email)).GetRawText();

    /// <summary>
    /// The stored accounts with this address, ignoring case, with the table and columns of
    /// data-model.md. No endpoint shows them before login.
    /// </summary>
    private static async Task<IReadOnlyList<JsonElement>> AccountsAsync(TestHost host, string email)
    {
        await using var database = await host.OpenDatabaseAsync();
        await using var query = new NpgsqlCommand(
            """SELECT row_to_json(a)::text FROM "Accounts" AS a WHERE lower(a."Email") = lower($1)""",
            database);
        query.Parameters.AddWithValue(email);
        await using var rows = await query.ExecuteReaderAsync(Cancel);
        var accounts = new List<JsonElement>();
        while (await rows.ReadAsync(Cancel))
        {
            accounts.Add(JsonDocument.Parse(rows.GetString(0)).RootElement);
        }

        return accounts;
    }
}

/// <summary>The edge case that the email cannot be sent. It measures time, so it runs alone.</summary>
[Collection(nameof(Timing))]
[Trait("Needs", "Docker")]
public class SignUpWithoutEmailTests(TestServices services)
{
    [Fact(DisplayName = "US1AS1 an email server that does not work neither delays nor changes the answer, and the account is kept")]
    public async Task US1AS1ABrokenEmailServerDoesNotChangeTheAnswer()
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        var working = SignUpDetails.New();
        using var usual = await client.SignUpAsync(working);
        await SignUpCalls.AssertAcceptedAsync(usual);
        await host.Mail.WaitForAsync(working.Email);
        var connections = host.MailServer.Connections;
        host.MailServer.Behaviour = MailServer.State.Silent;
        var details = SignUpDetails.New();
        var waited = Stopwatch.StartNew();

        using var response = await client.SignUpAsync(details);

        // One try to send takes up to 10 seconds (research.md 6). The answer does not wait for it.
        Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), $"the answer took {waited.Elapsed}");
        await SignUpCalls.AssertAcceptedAsync(response);
        Assert.Equal(await usual.WholeAnswerAsync(), await response.WholeAnswerAsync());

        // The account was kept, so the player can ask for the email again. The repair waits until the
        // first try has met the broken server. Else both emails go out, and the second replaces the
        // link of the first.
        await host.MailServer.WaitForConnectionAsync(connections + 1);
        host.MailServer.Behaviour = MailServer.State.Working;
        using var again = await client.RequestConfirmationEmailAsync(details.Email);
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        var email = (await host.Mail.WaitForAsync(details.Email))[0];
        using var confirmed = await client.ConfirmEmailAsync(email.TokenFor(AccountRequests.ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }
}

/// <summary>One host for the tests of the fields, which change nothing that another of them reads.</summary>
public sealed class SignUpHost(TestServices services) : IAsyncLifetime
{
    public TestHost Host { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Host = await services.StartHostAsync();

    public ValueTask DisposeAsync() => Host.DisposeAsync();
}

/// <summary>
/// US1-AS5 and FR-002, FR-003 and FR-006: the borders of every rule of signUp, with the field codes
/// of contracts/errors.md. Each request comes from a new connection.
/// </summary>
[Trait("Needs", "Docker")]
public class SignUpFieldTests(SignUpHost shared) : IClassFixture<SignUpHost>
{
    private static readonly string Printable = new([.. Enumerable.Range(' ', '~' - ' ' + 1).Select(code => (char)code)]);

    public static TheoryData<string, string> AcceptedPasswords => new()
    {
        { "12 characters", Guid.NewGuid().ToString("N")[..12] },
        { "128 characters", string.Concat(Enumerable.Range(0, 4).Select(_ => Guid.NewGuid().ToString("N"))) },
        { "only small letters", "qzjvkwpxmhtr" },
        { "with spaces", "violet kettle orbit 9" },
        { "every allowed character", Printable },
    };

    [Theory(DisplayName = "US1AS5 FR-002 a password at a border of the rules is accepted", DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(AcceptedPasswords))]
    public async Task US1AS5AnAllowedPasswordIsAccepted(string what, string password)
    {
        Assert.InRange(password.Length, 12, 128);

        using var response = await SendAsync("password", password);

        Assert.True(response.StatusCode == HttpStatusCode.Accepted, $"{what}: {(int)response.StatusCode}");
    }

    [Theory(DisplayName = "US1AS5 FR-002 a password that breaks a rule gets its field code")]
    [InlineData("", "required")]
    [InlineData(null, "required")]
    [InlineData("            ", "required")]
    [InlineData("vk29-qx7-mm", "too_short")]
    [InlineData("{129}", "too_long")]
    [InlineData("vk29-qx7-mm-ü", "invalid_characters")]
    [InlineData("vk29-qx7\tmm-pl", "invalid_characters")]
    [InlineData("passwordpassword", "too_common")]
    [InlineData("PasswordPassword", "too_common")]
    public Task US1AS5ARefusedPasswordGetsItsCode(string? password, string code) =>
        AssertFieldAsync("password", password?.Replace("{129}", new string('k', 129), StringComparison.Ordinal), code);

    [Theory(DisplayName = "US1AS5 FR-003 an allowed display name is accepted")]
    [InlineData("482")]
    [InlineData("Abcdefghij0123456789")]
    [InlineData("A1-b2_C3-d4")]
    public async Task US1AS5AnAllowedNameIsAccepted(string name)
    {
        using var response = await SendAsync("displayName", name);

        await SignUpCalls.AssertAcceptedAsync(response);
    }

    [Theory(DisplayName = "US1AS5 FR-003 a display name that breaks a rule gets its field code")]
    [InlineData("", "required")]
    [InlineData("ab", "too_short")]
    [InlineData("Abcdefghij0123456789x", "too_long")]
    [InlineData(" spaced ", "invalid_characters")]
    [InlineData("-abc", "invalid_characters")]
    [InlineData("abc_", "invalid_characters")]
    [InlineData("ab--cd", "invalid_characters")]
    [InlineData("Jos\u00e9123", "invalid_characters")]
    [InlineData("abcdef\n", "invalid_characters")]
    public Task US1AS5ARefusedNameGetsItsCode(string? name, string code) =>
        AssertFieldAsync("displayName", name, code);

    [Theory(DisplayName = "US1AS5 an email address that breaks a rule gets its field code")]
    [InlineData("", "required")]
    [InlineData("plain-address", "invalid_email")]
    [InlineData("player@@test.example", "invalid_email")]
    [InlineData("player@test.example\r\nBcc: other@test.example", "invalid_email")]
    public Task US1AS5ARefusedAddressGetsItsCode(string? email, string code) =>
        AssertFieldAsync("email", email, code);

    [Theory(DisplayName = "US1AS5 FR-006 the age and both versions must be accepted as they are now")]
    [InlineData("isAtLeast16", false, "must_accept")]
    [InlineData("termsVersion", "2000-01-01", "outdated")]
    [InlineData("privacyVersion", "2999-01-01", "outdated")]
    public Task US1AS5AcceptanceIsChecked(string field, object value, string code) =>
        AssertFieldAsync(field, value is bool yes ? yes : (string)value, code);

    private async Task<HttpResponseMessage> SendAsync(string field, JsonNode? value)
    {
        var request = SignUpCalls.Request(SignUpDetails.New());
        request[field] = value;
        using var client = shared.Host.Connect();
        return await client.PostSignUpAsync(request);
    }

    private async Task AssertFieldAsync(string field, JsonNode? value, string code)
    {
        using var response = await SendAsync(field, value);
        await SignUpCalls.AssertInvalidAsync(response, $"{field}: {code}");
    }
}

/// <summary>Requests and answers of signUp that <see cref="SignUpDetails"/> cannot express.</summary>
internal static class SignUpCalls
{
    public static JsonObject Request(SignUpDetails details) => new()
    {
        ["email"] = details.Email,
        ["password"] = details.Password,
        ["displayName"] = details.DisplayName,
        ["language"] = "en",
        ["isAtLeast16"] = true,
        ["termsVersion"] = Terms.Version,
        ["privacyVersion"] = Terms.PrivacyVersion,
    };

    public static async Task<HttpResponseMessage> PostSignUpAsync(this HttpClient client, JsonObject request)
    {
        using var content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json");
        return await client.PostAsync(
            new Uri("/api/v1/accounts", UriKind.Relative), content, TestContext.Current.CancellationToken);
    }

    /// <summary>202 without a body, and not to be stored, as openapi.yaml says.</summary>
    public static async Task AssertAcceptedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// A validation_failed answer with exactly these wrong fields, each written as
    /// "field: code", with several codes of a field separated by commas.
    /// </summary>
    public static async Task AssertInvalidAsync(HttpResponseMessage response, params string[] fields)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore, "the answer has no Cache-Control: no-store");
        var error = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        Assert.Equal("validation_failed", error.FieldText("code"));
        Assert.Equal(400, error.GetProperty("status").GetInt32());
        Assert.Matches(new Regex("^[0-9a-f]{32}$"), error.FieldText("traceId"));
        Assert.Equal(
            fields,
            error.GetProperty("errors").EnumerateObject()
                .Select(field => $"{field.Name}: {string.Join(',', field.Value.EnumerateArray().Select(code => code.GetString()))}")
                .Order(StringComparer.Ordinal));
    }

    public static string FieldText(this JsonElement item, string name) => item.GetProperty(name).GetString()!;

    public static DateTimeOffset FieldTime(this JsonElement item, string name) => item.GetProperty(name).GetDateTimeOffset();
}
