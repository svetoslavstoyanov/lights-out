using System.Security.Claims;

namespace LightsOut.Api.Common.Security;

public static class SignedInPlayer
{
    /// <summary>The account of the player who sent a private request.</summary>
    public static Guid AccountOf(ClaimsPrincipal player) => Guid.Parse(player.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
