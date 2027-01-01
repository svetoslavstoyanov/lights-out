using System.Net;
using System.Security.Cryptography;
using System.Text;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Contracts;
using LightsOut.Api.Features.Sessions.Contracts;
using LightsOut.Api.Features.Sessions.Repositories;

namespace LightsOut.Api.Features.Sessions.Services;

public sealed class LoginLock(ILoginAttemptRepository callersAttempts, IServiceScopeFactory scopes, TimeProvider time)
    : ILoginLock
{
    private const int Allowed = 5;

    /// <summary>How long an attempt counts, and how long the lock takes.</summary>
    internal static readonly TimeSpan Period = TimeSpan.FromMinutes(15);

    public async Task<TimeSpan?> TryStartAsync(string email)
    {
        // A scope has a database context of its own. That of the request would keep the values of an earlier
        // attempt, and could be in a transaction that is undone.
        await using var scope = scopes.CreateAsyncScope();
        var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptRepository>();
        await using var transaction = await BeginAsync(scope);
        var hash = HashOf(email);
        var state = await attempts.LockAsync(hash);
        var now = time.GetUtcNow();
        if (state.LockedUntil > now)
        {
            return state.LockedUntil - now;
        }

        List<DateTimeOffset> recent = [.. state.Attempts.Where(at => at + Period > now)];
        if (recent.Count >= Allowed)
        {
            // All are still being checked, or the API stopped before it knew the results.
            return recent.Min() + Period - now;
        }

        await attempts.SetAttemptsAsync(hash, [.. recent, now]);
        await transaction.CommitAsync();
        return null;
    }

    public async Task FailAsync(string email, IPAddress visitor)
    {
        await using var scope = scopes.CreateAsyncScope();
        var recorder = scope.ServiceProvider.GetRequiredService<ISecurityRecorder>();
        await using var transaction = await BeginAsync(scope);
        // The account cannot be deleted before the records with it are saved.
        var account = await scope.ServiceProvider.GetRequiredService<ILoginAccounts>().LockAsync(email);
        recorder.Add(SecurityRecordType.LoginFailed, visitor, account?.Id);
        // It empties the list, so of several failures at the same moment only one starts the lock.
        if (await scope.ServiceProvider.GetRequiredService<ILoginAttemptRepository>()
            .TryLockAddressAsync(HashOf(email), Allowed, time.GetUtcNow() + Period))
        {
            recorder.Add(SecurityRecordType.LoginLocked, visitor, account?.Id);
        }

        await transaction.CommitAsync();
    }

    public Task ForgetAsync(string email) => callersAttempts.DeleteAsync(HashOf(email));

    private static Task<ITransaction> BeginAsync(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ITransactions>().BeginAsync();

    private static byte[] HashOf(string email) => SHA256.HashData(Encoding.UTF8.GetBytes(email));
}
