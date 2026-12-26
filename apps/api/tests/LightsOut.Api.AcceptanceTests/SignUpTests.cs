using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LightsOut.Api.AcceptanceTests.Support;
using Npgsql;

namespace LightsOut.Api.AcceptanceTests;

/// <summary>
/// signUp of specs/002-accounts/contracts/openapi.yaml: what happens to the account and its email.
/// The rules of the fields are in SignUpFieldTests, and the limits of FR-010 mostly in LimitTests.
/// </summary>
[Trait("Needs", "Docker")]
public class SignUpTests(TestServices services)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // US1-AS1

    [Fact(DisplayName = "US1AS1 valid details are accepted and a confirmation email with a link is sent")]
    public async Task US1AS1ValidDetailsGetAConfirmationEmail()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        using var client = host.Connect();

        using var response = await client.SignUpAsync(details);

        await SignUpCalls.AssertAcceptedAsync(response);
        var email = Assert.Single(await host.Mail.WaitForAsync(details.Email));
        Assert.StartsWith(TestHost.WebUrl + "/", email.LinkTo(AccountRequests.ConfirmEmailPage).AbsoluteUri, StringComparison.Ordinal);
        Assert.NotEmpty(email.TokenFor(AccountRequests.ConfirmEmailPage));
    }

    [Fact(DisplayName = "US1AS1 the account is stored unconfirmed, with the display name, language and accepted versions")]
    public async Task US1AS1TheAccountIsStoredUnconfirmed()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var before = host.Clock.GetUtcNow().AddSeconds(-1);

        await SignUpAsync(host, details);

        var after = host.Clock.GetUtcNow().AddSeconds(1);
        var account = Assert.Single(await AccountsAsync(host, details.Email));
        Assert.Equal(details.Email, account.FieldText("Email"));
        Assert.Equal(details.DisplayName, account.FieldText("UserName"));
        Assert.Equal("en", account.FieldText("Language"));
        Assert.False(account.GetProperty("EmailConfirmed").GetBoolean());
        Assert.Equal(Terms.Version, account.FieldText("TermsVersion"));
        Assert.Equal(Terms.Version, account.FieldText("PrivacyVersion"));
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

    [Theory(DisplayName = "US1AS1 a language that the app does not have becomes en")]
    [InlineData("xx")]
    [InlineData("zz-ZZ")]
    [InlineData("not a language")]
    public async Task US1AS1AnUnknownLanguageBecomesEnglish(string language)
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();
        var request = SignUpCalls.Request(details);
        request["language"] = language;
        using var client = host.Connect();

        using var response = await client.PostSignUpAsync(request);

        await SignUpCalls.AssertAcceptedAsync(response);
        Assert.Equal("en", Assert.Single(await AccountsAsync(host, details.Email)).FieldText("Language"));
    }

    [Fact(DisplayName = "US1AS1 spaces around the email address are removed")]
    public async Task US1AS1SpacesAroundTheAddressAreRemoved()
    {
        await using var host = await services.StartHostAsync();
        var details = SignUpDetails.New();

        await SignUpAsync(host, details with { Email = $"  {details.Email}  " });

        var account = Assert.Single(await AccountsAsync(host, details.Email));
        Assert.Equal(details.Email, account.FieldText("Email"));
        Assert.Single(await host.Mail.WaitForAsync(details.Email));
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
        await ConfirmedAsync(host, owner);
        var stored = Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText();
        host.Clock.Advance(TimeSpan.FromDays(1));
        using var client = host.Connect();

        using var response = await client.SignUpAsync(SignUpDetails.New(owner.Email));

        await SignUpCalls.AssertAcceptedAsync(response);
        var notice = (await host.Mail.WaitForAsync(owner.Email, 2))[0];
        Assert.DoesNotContain(notice.Links, link => link.AbsolutePath == AccountRequests.ConfirmEmailPage);
        Assert.StartsWith(TestHost.WebUrl + "/", notice.LinkTo("/log-in").AbsoluteUri, StringComparison.Ordinal);
        Assert.StartsWith(TestHost.WebUrl + "/", notice.LinkTo("/forgot-password").AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(stored, Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText());
    }

    [Fact(DisplayName = "US1AS3 a confirmed address in other upper and lower case is the same account")]
    public async Task US1AS3AConfirmedAddressInOtherCaseIsTheSameAccount()
    {
        await using var host = await services.StartHostAsync();
        var owner = SignUpDetails.New();
        await ConfirmedAsync(host, owner);
        var stored = Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText();

        await SignUpAsync(host, SignUpDetails.New(owner.Email.ToUpperInvariant()));

        var notice = (await host.Mail.WaitForAsync(owner.Email, 2))[0];
        Assert.DoesNotContain(notice.Links, link => link.AbsolutePath == AccountRequests.ConfirmEmailPage);
        Assert.Equal(stored, Assert.Single(await AccountsAsync(host, owner.Email)).GetRawText());
    }

    // US1-AS6

    [Fact(DisplayName = "US1AS6 signing up again replaces the password, name and terms acceptance of an unconfirmed account")]
    public async Task US1AS6TheNewDetailsReplaceTheOldOnes()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(first);
        var old = Assert.Single(await AccountsAsync(host, first.Email));
        host.Clock.Advance(TimeSpan.FromDays(2));
        var before = host.Clock.GetUtcNow().AddSeconds(-1);
        var second = SignUpDetails.New(first.Email);
        using var client = host.Connect();

        using var response = await client.SignUpAsync(second);

        await SignUpCalls.AssertAcceptedAsync(response);
        var account = Assert.Single(await AccountsAsync(host, first.Email));
        Assert.Equal(second.DisplayName, account.FieldText("UserName"));
        Assert.NotEqual(old.FieldText("PasswordHash"), account.FieldText("PasswordHash"));
        Assert.False(account.GetProperty("EmailConfirmed").GetBoolean());
        Assert.InRange(account.FieldTime("SignedUpAt"), before, host.Clock.GetUtcNow().AddSeconds(1));
        Assert.InRange(account.FieldTime("TermsAcceptedAt"), before, host.Clock.GetUtcNow().AddSeconds(1));
        var emails = await host.Mail.WaitForAsync(first.Email, 2);
        Assert.NotEqual(
            emails[1].TokenFor(AccountRequests.ConfirmEmailPage),
            emails[0].TokenFor(AccountRequests.ConfirmEmailPage));
    }

    [Fact(DisplayName = "US1AS6 after signing up again the older link is replaced and only the new password confirms")]
    public async Task US1AS6OlderLinksStopWorking()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        var oldToken = (await host.SignUpAndWaitForEmailAsync(first)).TokenFor(AccountRequests.ConfirmEmailPage);
        var second = SignUpDetails.New(first.Email);
        await SignUpAsync(host, second);
        var newToken = (await host.Mail.WaitForAsync(first.Email, 2))[0].TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();

        Assert.Equal("replaced", await LinkStateAsync(client, oldToken));
        using var withOldLink = await client.ConfirmEmailAsync(oldToken, second.Password);
        await AssertCodeAsync(withOldLink, "link_replaced");
        using var withOldPassword = await client.ConfirmEmailAsync(newToken, first.Password);
        await AssertCodeAsync(withOldPassword, "wrong_password");
        using var confirmed = await client.ConfirmEmailAsync(newToken, second.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    [Fact(DisplayName = "US1AS6 a new sign-up replaces the older link even when its own email cannot be sent")]
    public async Task US1AS6TheOlderLinkIsReplacedWithoutANewEmail()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        var oldToken = (await host.SignUpAndWaitForEmailAsync(first)).TokenFor(AccountRequests.ConfirmEmailPage);
        host.MailServer.Behaviour = MailServer.State.Refusing;

        await SignUpAsync(host, SignUpDetails.New(first.Email));

        using var client = host.Connect();
        Assert.Equal("replaced", await LinkStateAsync(client, oldToken));
    }

    [Fact(DisplayName = "US1AS6 an unconfirmed address in other upper and lower case is the same account")]
    public async Task US1AS6AnUnconfirmedAddressInOtherCaseIsTheSameAccount()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(first);
        var second = SignUpDetails.New(first.Email.ToUpperInvariant());

        await SignUpAsync(host, second);

        var account = Assert.Single(await AccountsAsync(host, first.Email));
        Assert.Equal(second.DisplayName, account.FieldText("UserName"));
        await host.Mail.WaitForAsync(first.Email, 2);
    }

    [Fact(DisplayName = "US1AS6 the name that a new sign-up gave up is free again")]
    public async Task US1AS6TheReplacedNameIsFree()
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        await SignUpAsync(host, first);
        await SignUpAsync(host, SignUpDetails.New(first.Email));

        await SignUpAsync(host, SignUpDetails.New() with { DisplayName = first.DisplayName });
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

    [Fact(DisplayName = "FR-020 replacing an unconfirmed account is recorded as a sign-up, a confirmed address is not")]
    public async Task FR020OnlyACreatedOrReplacedAccountIsRecorded()
    {
        await using var host = await services.StartHostAsync();
        var owner = SignUpDetails.New();
        await SignUpAsync(host, owner);
        var second = SignUpDetails.New(owner.Email);
        await SignUpAsync(host, second);
        Assert.Equal(2, (await host.SecurityRecordsAsync()).Count(record => record.Type == "signedUp"));
        var token = (await host.Mail.WaitForAsync(owner.Email, 2))[0].TokenFor(AccountRequests.ConfirmEmailPage);
        using var client = host.Connect();
        using var confirmed = await client.ConfirmEmailAsync(token, second.Password);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        await SignUpAsync(host, SignUpDetails.New(owner.Email));
        await host.Mail.WaitForAsync(owner.Email, 3);

        Assert.Equal(2, (await host.SecurityRecordsAsync()).Count(record => record.Type == "signedUp"));
    }

    // SC-004

    [Fact(DisplayName = "US1AS3 US1AS6 SC-004 a new, an unconfirmed and a confirmed address get the same whole answer")]
    public async Task SC004EveryAddressGetsTheSameAnswer()
    {
        await using var host = await services.StartHostAsync();
        var unconfirmed = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(unconfirmed);
        var confirmed = SignUpDetails.New();
        await ConfirmedAsync(host, confirmed);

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
        await ConfirmedAsync(host, confirmed);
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

    [Theory(DisplayName = "US1AS5 the name of another account is taken, whether confirmed or not and in any case")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task US1AS5TheNameOfAnotherAccountIsTaken(bool confirmed, bool otherCase)
    {
        await using var host = await services.StartHostAsync();
        var holder = SignUpDetails.New();
        if (confirmed)
        {
            await ConfirmedAsync(host, holder);
        }
        else
        {
            await host.SignUpAndWaitForEmailAsync(holder);
        }

        var late = SignUpDetails.New() with
        {
            DisplayName = otherCase ? holder.DisplayName.ToUpperInvariant() : holder.DisplayName,
        };
        if (otherCase)
        {
            Assert.NotEqual(holder.DisplayName, late.DisplayName);
        }

        using var client = host.Connect();
        using var response = await client.SignUpAsync(late);

        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
        Assert.Empty(await AccountsAsync(host, late.Email));
        await host.DisposeAsync();
        Assert.Empty(await host.Mail.ToAsync(late.Email));
    }

    [Theory(DisplayName = "US1AS6 signing up again with the same address and name is accepted, also in other case")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task US1AS6TheOwnUnconfirmedNameIsNotTaken(bool otherCase)
    {
        await using var host = await services.StartHostAsync();
        var first = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(first);
        var again = SignUpDetails.New(first.Email) with
        {
            DisplayName = otherCase ? first.DisplayName.ToUpperInvariant() : first.DisplayName,
        };

        await SignUpAsync(host, again);

        Assert.Equal(again.DisplayName, Assert.Single(await AccountsAsync(host, first.Email)).FieldText("UserName"));
        await host.Mail.WaitForAsync(first.Email, 2);
    }

    [Fact(DisplayName = "US1AS5 an unconfirmed address cannot take the name of another account")]
    public async Task US1AS5AnUnconfirmedAccountCannotTakeAnothersName()
    {
        await using var host = await services.StartHostAsync();
        var holder = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(holder);
        var other = SignUpDetails.New();
        await host.SignUpAndWaitForEmailAsync(other);
        var stored = Assert.Single(await AccountsAsync(host, other.Email)).GetRawText();
        using var client = host.Connect();

        using var response = await client.SignUpAsync(SignUpDetails.New(other.Email) with { DisplayName = holder.DisplayName });

        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
        Assert.Equal(stored, Assert.Single(await AccountsAsync(host, other.Email)).GetRawText());
    }

    // FR-011 names the address and name of the same unconfirmed account as the only exception.
    [Fact(DisplayName = "US1AS5 the name of a confirmed account is taken, also with its own address")]
    public async Task US1AS5TheNameOfAConfirmedAccountIsTakenWithItsOwnAddress()
    {
        await using var host = await services.StartHostAsync();
        var owner = SignUpDetails.New();
        await ConfirmedAsync(host, owner);
        using var client = host.Connect();

        using var response = await client.SignUpAsync(SignUpDetails.New(owner.Email) with { DisplayName = owner.DisplayName });

        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
    }

    [Fact(DisplayName = "US1AS5 of the people who take one name at the same moment only one succeeds")]
    public async Task US1AS5OnlyOneGetsANameAtTheSameMoment()
    {
        await using var host = await services.StartHostAsync();
        var losers = new List<string>();

        // Several rounds, because one round may happen to run one request after another.
        for (var round = 0; round < 5; round++)
        {
            var first = SignUpDetails.New();
            var people = Enumerable.Range(0, 8)
                .Select(number => SignUpDetails.New() with
                {
                    DisplayName = number % 2 == 0 ? first.DisplayName : first.DisplayName.ToUpperInvariant(),
                })
                .ToArray();

            var answers = await Task.WhenAll(people.Select(async person =>
            {
                using var client = host.Connect();
                return (Person: person, Response: await client.SignUpAsync(person));
            }));

            Assert.Single(answers, answer => answer.Response.StatusCode == HttpStatusCode.Accepted);
            var accounts = 0;
            foreach (var (person, response) in answers)
            {
                using (response)
                {
                    accounts += (await AccountsAsync(host, person.Email)).Count;
                    if (response.StatusCode != HttpStatusCode.Accepted)
                    {
                        await SignUpCalls.AssertInvalidAsync(response, "displayName: taken");
                        losers.Add(person.Email);
                    }
                }
            }

            Assert.Equal(1, accounts);
        }

        await host.DisposeAsync();
        foreach (var address in losers)
        {
            Assert.Empty(await host.Mail.ToAsync(address));
        }
    }

    // US1-AS5

    [Fact(DisplayName = "US1AS5 every wrong field is reported at once")]
    public async Task US1AS5EveryWrongFieldIsReportedAtOnce()
    {
        await using var host = await services.StartHostAsync();
        var request = SignUpCalls.Request(SignUpDetails.New());
        request["email"] = "not-an-address";
        request["password"] = "twelve-or-more-ü";
        request["displayName"] = "has a space";
        request.Remove("language");
        request["isAtLeast16"] = false;
        request["termsVersion"] = "2000-01-01";
        request["privacyVersion"] = "2000-01-01";
        using var client = host.Connect();

        using var response = await client.PostSignUpAsync(request);

        await SignUpCalls.AssertInvalidAsync(
            response,
            "displayName: invalid_characters",
            "email: invalid_email",
            "isAtLeast16: must_accept",
            "language: required",
            "password: invalid_characters",
            "privacyVersion: outdated",
            "termsVersion: outdated");
    }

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

    [Fact(DisplayName = "FR-010 sign-ups that break a rule of a field do not count towards the connection limit")]
    public async Task FR010InvalidSignUpsDoNotCount()
    {
        await using var host = await services.StartHostAsync(
            new Dictionary<string, string> { ["LIMIT_SIGN_UPS"] = "2" });
        using var client = host.Connect();
        (string Field, JsonNode? Value)[] mistakes =
        [
            ("email", "not-an-address"),
            ("password", "short"),
            ("displayName", "has a space"),
            ("isAtLeast16", false),
            ("language", null),
        ];
        foreach (var (field, value) in mistakes)
        {
            var request = SignUpCalls.Request(SignUpDetails.New());
            request[field] = value;
            using var invalid = await client.PostSignUpAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        for (var allowed = 0; allowed < 2; allowed++)
        {
            using var accepted = await client.SignUpAsync(SignUpDetails.New());
            await SignUpCalls.AssertAcceptedAsync(accepted);
        }

        using var refused = await client.SignUpAsync(SignUpDetails.New());
        await refused.AssertTooManyRequestsAsync();
    }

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

    private static async Task ConfirmedAsync(TestHost host, SignUpDetails details)
    {
        var email = await host.SignUpAndWaitForEmailAsync(details);
        using var client = host.Connect();
        using var response = await client.ConfirmEmailAsync(email.TokenFor(AccountRequests.ConfirmEmailPage), details.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<string?> LinkStateAsync(HttpClient client, string token)
    {
        var body = new JsonObject { ["token"] = token, ["purpose"] = "confirmEmail" };
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri("/api/v1/email-link-checks", UriKind.Relative), content, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.FieldText("state");
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(code, error.FieldText("code"));
    }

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
    [Theory(DisplayName = "US1AS1 an email server that does not work neither delays nor changes the answer, and the account is kept")]
    [InlineData(MailServer.State.Silent)]
    [InlineData(MailServer.State.Refusing)]
    public async Task US1AS1ABrokenEmailServerDoesNotChangeTheAnswer(MailServer.State broken)
    {
        await using var host = await services.StartHostAsync();
        using var client = host.Connect();
        var working = SignUpDetails.New();
        using var usual = await client.SignUpAsync(working);
        await SignUpCalls.AssertAcceptedAsync(usual);
        await host.Mail.WaitForAsync(working.Email);
        host.MailServer.Behaviour = broken;
        var details = SignUpDetails.New();
        var waited = Stopwatch.StartNew();

        using var response = await client.SignUpAsync(details);

        // One try to send takes up to 10 seconds (research.md 6). The answer does not wait for it.
        Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), $"the answer took {waited.Elapsed}");
        await SignUpCalls.AssertAcceptedAsync(response);
        Assert.Equal(await usual.WholeAnswerAsync(), await response.WholeAnswerAsync());

        // The account was kept, so the player can ask for the email again.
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
        { "only digits", "839201746558" },
        { "only capital letters", "QZJVKWPXMHTR" },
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
    [InlineData("vk29-qx7-mm", "too_short")]
    [InlineData("vk29-qx7-mm-ü", "invalid_characters")]
    [InlineData("vk29-qx7-mm-é", "invalid_characters")]
    [InlineData("vk29-qx7-пароль", "invalid_characters")]
    [InlineData("vk29-qx7-mm-😀", "invalid_characters")]
    [InlineData("vk29-qx7\tmm-pl", "invalid_characters")]
    [InlineData("vk29-qx7\nmm-pl", "invalid_characters")]
    [InlineData("vk29-qx7-mm-pl\n", "invalid_characters")]
    [InlineData("vk29-qx7\rmm-pl", "invalid_characters")]
    [InlineData("vk29-qx7\u0000mm-pl", "invalid_characters")]
    [InlineData("vk29-qx7\u007fmm-pl", "invalid_characters")]
    [InlineData("vk29-qx7\u00a0mm-pl", "invalid_characters")]
    [InlineData("passwordpassword", "too_common")]
    [InlineData("PasswordPassword", "too_common")]
    [InlineData("123456789012", "too_common")]
    [InlineData("qwertyuiop123", "too_common")]
    public Task US1AS5ARefusedPasswordGetsItsCode(string? password, string code) =>
        AssertFieldAsync("password", password, code);

    [Fact(DisplayName = "US1AS5 FR-002 a password of 129 characters is too long")]
    public Task US1AS5APasswordOf129CharactersIsTooLong() =>
        AssertFieldAsync("password", new string('v', 100) + Guid.NewGuid().ToString("N")[..29], "too_long");

    [Theory(DisplayName = "US1AS5 FR-003 an allowed display name is accepted")]
    [InlineData("qzj")]
    [InlineData("482")]
    [InlineData("Abcdefghij0123456789")]
    [InlineData("a-b_c")]
    [InlineData("A1-b2_C3-d4")]
    public async Task US1AS5AnAllowedNameIsAccepted(string name)
    {
        using var response = await SendAsync("displayName", name);

        await SignUpCalls.AssertAcceptedAsync(response);
    }

    [Theory(DisplayName = "US1AS5 FR-003 a display name that breaks a rule gets its field code")]
    [InlineData("", "required")]
    [InlineData(null, "required")]
    [InlineData("ab", "too_short")]
    [InlineData("Abcdefghij0123456789x", "too_long")]
    [InlineData("has space", "invalid_characters")]
    [InlineData(" spaced ", "invalid_characters")]
    [InlineData("-abc", "invalid_characters")]
    [InlineData("abc-", "invalid_characters")]
    [InlineData("_abc", "invalid_characters")]
    [InlineData("abc_", "invalid_characters")]
    [InlineData("ab--cd", "invalid_characters")]
    [InlineData("ab__cd", "invalid_characters")]
    [InlineData("ab-_cd", "invalid_characters")]
    [InlineData("abc.def", "invalid_characters")]
    [InlineData("abc@def", "invalid_characters")]
    [InlineData("Jos\u00e9123", "invalid_characters")]
    [InlineData("Иван123", "invalid_characters")]
    [InlineData("\uff21\uff22\uff23", "invalid_characters")]
    [InlineData("abc😀", "invalid_characters")]
    [InlineData("abc\tdef", "invalid_characters")]
    [InlineData("abcdef\n", "invalid_characters")]
    public Task US1AS5ARefusedNameGetsItsCode(string? name, string code) =>
        AssertFieldAsync("displayName", name, code);

    [Theory(DisplayName = "US1AS5 an email address that breaks a rule gets its field code")]
    [InlineData("", "required")]
    [InlineData(null, "required")]
    [InlineData("plain-address", "invalid_email")]
    [InlineData("player@", "invalid_email")]
    [InlineData("@test.example", "invalid_email")]
    [InlineData("player@@test.example", "invalid_email")]
    [InlineData("player@test.example\r\nBcc: other@test.example", "invalid_email")]
    public Task US1AS5ARefusedAddressGetsItsCode(string? email, string code) =>
        AssertFieldAsync("email", email, code);

    [Fact(DisplayName = "US1AS5 an email address of 254 characters is accepted")]
    public async Task US1AS5AnAddressOf254CharactersIsAccepted()
    {
        using var response = await SendAsync("email", AddressOf(254));

        await SignUpCalls.AssertAcceptedAsync(response);
    }

    [Fact(DisplayName = "US1AS5 an email address of 255 characters is too long")]
    public Task US1AS5AnAddressOf255CharactersIsTooLong() =>
        AssertFieldAsync("email", AddressOf(255), "too_long");

    [Theory(DisplayName = "US1AS5 FR-006 the age and both versions must be accepted as they are now")]
    [InlineData("isAtLeast16", false, "must_accept")]
    [InlineData("isAtLeast16", null, "required")]
    [InlineData("termsVersion", "2000-01-01", "outdated")]
    [InlineData("termsVersion", "2999-01-01", "outdated")]
    [InlineData("termsVersion", "", "required")]
    [InlineData("termsVersion", null, "required")]
    [InlineData("privacyVersion", "2000-01-01", "outdated")]
    [InlineData("privacyVersion", "2999-01-01", "outdated")]
    [InlineData("privacyVersion", "", "required")]
    [InlineData("privacyVersion", null, "required")]
    public Task US1AS5AcceptanceIsChecked(string field, object? value, string code) =>
        AssertFieldAsync(
            field,
            value switch { bool yes => yes, string text => text, _ => null },
            code);

    [Theory(DisplayName = "US1AS5 a field that is left out is required")]
    [InlineData("email")]
    [InlineData("password")]
    [InlineData("displayName")]
    [InlineData("language")]
    [InlineData("isAtLeast16")]
    [InlineData("termsVersion")]
    [InlineData("privacyVersion")]
    public async Task US1AS5AMissingFieldIsRequired(string field)
    {
        var request = SignUpCalls.Request(SignUpDetails.New());
        Assert.True(request.Remove(field));
        using var client = shared.Host.Connect();

        using var response = await client.PostSignUpAsync(request);

        await SignUpCalls.AssertInvalidAsync(response, $"{field}: required");
    }

    /// <summary>A valid address of this length, with parts no longer than email allows.</summary>
    private static string AddressOf(int length)
    {
        var local = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var start = $"{local}@{new string('b', 63)}.{new string('c', 63)}.";
        var address = start + new string('d', length - start.Length - ".example".Length) + ".example";
        Assert.Equal(length, address.Length);
        return address;
    }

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
        ["privacyVersion"] = Terms.Version,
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
