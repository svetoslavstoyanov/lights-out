using System.Net;
using LightsOut.Api.Features.Accounts.Repositories;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// Asks a logged-in player for their password before a change that matters. It counts as a login
/// attempt for the address of the account.
/// </summary>
public interface ICurrentPassword
{
    /// <summary>
    /// Does <paramref name="work"/> if the password is right, and returns null. Otherwise it returns the
    /// reason, and nothing has changed except the counted attempt.
    /// The work gets the account as it is now and uses the repositories of the same request, in a
    /// transaction that is saved and committed after it. If it returns a reason or throws, all of it is
    /// undone. It holds the lock of the account, so it must not hash a password, nor wait for a security
    /// record with a connection of its own, which would wait for this lock forever.
    /// </summary>
    Task<ProblemHttpResult?> ConfirmAsync(
        Guid accountId, string password, IPAddress visitor, Func<AccountState, Task<ProblemHttpResult?>> work);
}
