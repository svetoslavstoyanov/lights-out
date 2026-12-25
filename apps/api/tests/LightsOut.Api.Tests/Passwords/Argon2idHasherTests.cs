using LightsOut.Api.Accounts;
using LightsOut.Api.Passwords;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LightsOut.Api.Tests.Passwords;

public class Argon2idHasherTests
{
    private const string Password = "correct horse battery staple";

    // From libsodium's own tests, "tv3" in test/default/pwhash_argon2id.c of release 1.0.22.
    private const string PublishedHash =
        "$argon2id$v=19$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE";

    private readonly Argon2idHasher _hasher = new(new SemaphoreSlim(2));

    [Fact]
    public async Task AHashNamesItsSettingsAndIsDifferentEachTime()
    {
        var first = await _hasher.HashAsync(Password);
        var second = await _hasher.HashAsync(Password);

        Assert.Matches(@"^\$argon2id\$v=19\$m=19456,t=2,p=1\$[A-Za-z0-9+/]{22}\$[A-Za-z0-9+/]{43}$", first);
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData(Password, PasswordVerificationResult.Success)]
    [InlineData("Correct horse battery staple", PasswordVerificationResult.Failed)]
    [InlineData("", PasswordVerificationResult.Failed)]
    public async Task OnlyTheRightPasswordIsAccepted(string password, PasswordVerificationResult expected)
    {
        var hash = await _hasher.HashAsync(Password);

        Assert.Equal(expected, await _hasher.VerifyAsync(hash, password));
    }

    [Theory]
    [InlineData("", PublishedHash)]
    [InlineData(
        "^T5H$JYt39n%K*j:W]!1s?vg!:jGi]Ax?..l7[p0v:1jHTpla9;]bUN;?bWyCbtqg ",
        "$argon2id$v=19$m=4096,t=19,p=1$PkEgMTYtYnl0ZXMgc2FsdA$ltB/ue1kPtBMBGfsysMpPigE6hiNEKZ9vs8vLNVDQGA")]
    public async Task APublishedHashWithOtherSettingsIsRightAndNeedsANewHash(string password, string hash)
    {
        Assert.Equal(PasswordVerificationResult.SuccessRehashNeeded, await _hasher.VerifyAsync(hash, password));
        Assert.Equal(PasswordVerificationResult.Failed, await _hasher.VerifyAsync(hash, "wrong"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a hash")]
    // Another method, version or number of lanes.
    [InlineData("$argon2i$v=19$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=16$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=19$m=4882,t=2,p=2$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    // Settings that Argon2id does not allow, or that no server can work with.
    [InlineData("$argon2id$v=19$m=7,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=19$m=4882,t=0,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=19$m=4294967295,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=19$m=99999999999999999999,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    // A salt or a hash that is cut off, missing or not Base64, and text after the end.
    [InlineData("$argon2id$v=19$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEO$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData("$argon2id$v=19$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9r")]
    [InlineData("$argon2id$v=19$m=4882,t=2,p=1$bA81arsiXysd3WbTRzmEOw$")]
    [InlineData("$argon2id$v=19$m=4882,t=2,p=1$!A81arsiXysd3WbTRzmEOw$Nm8QBM+7RH1DXo9rvp5cwKEOOOfD2g6JuxlXihoNcpE")]
    [InlineData(PublishedHash + "\n")]
    [InlineData(PublishedHash + "$")]
    public async Task ADamagedHashAcceptsNoPassword(string hash)
    {
        Assert.Equal(PasswordVerificationResult.Failed, await _hasher.VerifyAsync(hash, ""));
    }

    [Fact]
    public async Task LoginsWaitForAPlaceWithoutHoldingAThread()
    {
        using var places = new SemaphoreSlim(0);
        var hasher = new Argon2idHasher(places);

        // All calls return to this one thread, although none of them may work yet.
        var logins = Enumerable.Range(0, 50).Select(_ => hasher.VerifyAsync(PublishedHash, "")).ToArray();
        var signUp = hasher.HashAsync(Password);
        Assert.DoesNotContain(logins, login => login.IsCompleted);
        Assert.False(signUp.IsCompleted);

        // One place is enough for all, so each gives it back.
        places.Release();
        await Task.WhenAll([.. logins, signUp]).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal(1, places.CurrentCount);
    }

    [Fact]
    public async Task IdentityUsesTheHasherAndItsPlaces()
    {
        await using var api = new TestApi();
        await using var scope = api.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();
        var hasher = api.Services.GetRequiredService<Argon2idHasher>();
        var account = new Account { Language = "en", TermsVersion = "2026-12-25", PrivacyVersion = "2026-12-25" };

        var hash = identity.HashPassword(account, Password);

        Assert.Equal(PasswordVerificationResult.Success, await hasher.VerifyAsync(hash, Password));
        Assert.Equal(PasswordVerificationResult.Success, identity.VerifyHashedPassword(account, hash, Password));
        Assert.Equal(PasswordVerificationResult.Failed, identity.VerifyHashedPassword(account, hash, "wrong"));
        Assert.Equal(
            PasswordVerificationResult.SuccessRehashNeeded,
            identity.VerifyHashedPassword(account, PublishedHash, ""));
    }

    [Fact]
    public async Task IdentityWaitsForAPlaceToo()
    {
        using var places = new SemaphoreSlim(0);
        var identity = new IdentityPasswordHasher<object>(new Argon2idHasher(places));

        var hash = Task.Run(() => identity.HashPassword(new object(), Password), TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<TimeoutException>(
            () => hash.WaitAsync(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));

        places.Release();
        await hash;
        Assert.Equal(1, places.CurrentCount);
    }
}
