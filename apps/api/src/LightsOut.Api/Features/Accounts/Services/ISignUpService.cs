using System.Net;
using LightsOut.Api.Features.Accounts.Requests;

namespace LightsOut.Api.Features.Accounts.Services;

/// <summary>
/// Creates accounts. A caller must not learn whether an address has one: the answer, the name that is
/// held and, as far as possible, the work are the same for a new, an unconfirmed and a confirmed address.
/// </summary>
public interface ISignUpService
{
    /// <summary>Returns false if the display name is taken. Every other result looks the same.</summary>
    Task<bool> TryAddAsync(SignUpRequest request, IPAddress visitor);
}
