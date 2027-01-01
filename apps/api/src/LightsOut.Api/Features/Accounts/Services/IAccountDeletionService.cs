using System.Net;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Deletes the account of a logged-in player.</summary>
public interface IAccountDeletionService
{
    /// <summary>
    /// Returns null if the account is deleted, and otherwise the reason. It does not stop when the
    /// browser hangs up.
    /// </summary>
    Task<ProblemHttpResult?> DeleteAsync(Guid accountId, string password, IPAddress visitor);
}
