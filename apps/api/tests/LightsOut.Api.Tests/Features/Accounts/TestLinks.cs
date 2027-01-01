using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;

namespace LightsOut.Api.Tests.Features.Accounts;

/// <summary>Email links that a test saves or uses itself.</summary>
internal static class TestLinks
{
    public static EmailLinkService In(AppDbContext data, TimeProvider clock) => new(new EmailLinkRepository(data), clock);
}
