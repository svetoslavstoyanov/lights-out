using System.Net;
using System.Net.Http.Json;
using LightsOut.Api.Features.Accounts.Entities;
using LightsOut.Api.Features.Accounts.Requests;
using LightsOut.Api.Tests.Common.Security;
using LightsOut.Api.Tests.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>
/// What the acceptance tests of signUp do not show: someone confirms the address at the same moment.
/// </summary>
[Trait("Needs", "Docker")]
public sealed class SignUpTests : IClassFixture<TestDatabase>, IAsyncDisposable
{
    private readonly TestDatabase _database;
    private readonly TestApi _api;
    private readonly WebApplicationFactory<Program> _app;

    public SignUpTests(TestDatabase database)
    {
        _database = database;
        _api = new TestApi(database.Port);
        _app = _api.WithEndpoints(_ => { });
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        await _api.DisposeAsync();
    }

    private async Task SignUpAsync(string email)
    {
        using var client = _app.ConnectFrom("127.0.0.1", "192.0.2.1");
        using var response = await client.PostAsJsonAsync(new Uri("/api/v1/accounts", UriKind.Relative), new
        {
            email,
            password = "violet kettle orbit 9",
            displayName = $"p{Guid.NewGuid():N}"[..20],
            language = "en",
            isAtLeast16 = true,
            termsVersion = LegalVersions.Terms,
            privacyVersion = LegalVersions.Privacy,
        }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private async Task<Account> AccountAsync(string email)
    {
        await using var data = _database.Open();
        return await data.Users.SingleAsync(one => one.Email == email, Cancel);
    }

    [Fact]
    public async Task ASignUpWaitsForAChangeOfItsAccountAndThenSeesIt()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        await SignUpAsync(email);
        var before = await AccountAsync(email);
        await using var data = _database.Open();
        await using var confirming = await data.Database.BeginTransactionAsync(Cancel);
        await data.Users.Where(one => one.Id == before.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.EmailConfirmed, true), Cancel);

        var signUp = SignUpAsync(email);
        for (var time = 0; !await _database.OneWaitsAsync(); time++)
        {
            Assert.True(time < 400, "Nothing waits");
            await Task.Delay(50, Cancel);
        }

        await confirming.CommitAsync(Cancel);
        await signUp;

        var after = await AccountAsync(email);
        Assert.Equal((before.UserName, before.PasswordHash), (after.UserName, after.PasswordHash));
        Assert.True(await data.ReservedNames.AnyAsync(one => one.AccountId == after.Id, Cancel));
    }
}
