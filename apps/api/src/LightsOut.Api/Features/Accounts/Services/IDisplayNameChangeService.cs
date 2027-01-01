using System.Net;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>Changes the display name of a logged-in player.</summary>
public interface IDisplayNameChangeService
{
    /// <summary>
    /// Returns null if the account has the name now, and otherwise the reason. The name it already has
    /// is accepted, and then nothing is saved or recorded.
    /// </summary>
    Task<ProblemHttpResult?> ChangeAsync(Guid accountId, string displayName, IPAddress visitor);
}
