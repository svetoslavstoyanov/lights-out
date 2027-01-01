using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Repositories;
using LightsOut.Api.Features.Sessions.Services;

namespace LightsOut.Api.Tests.Features.Sessions;

/// <summary>Sessions that a test saves itself, without a login.</summary>
internal sealed class TestSessions(TimeProvider clock)
{
    /// <summary>Adds a session that the caller saves, and returns its key.</summary>
    public string Add(AppDbContext data, Guid accountId, bool stayLoggedIn) =>
        new SessionService(new SessionRepository(data), clock).Add(accountId, stayLoggedIn);
}
