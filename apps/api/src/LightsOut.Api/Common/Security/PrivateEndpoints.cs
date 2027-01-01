using Microsoft.AspNetCore.Authorization;

namespace LightsOut.Api.Common.Security;

public static class PrivateEndpoints
{
    /// <summary>
    /// Whether an endpoint with this metadata is private. Every action is, unless it has
    /// <c>[AllowAnonymous]</c>. Its session is checked before its request is read and before its limits.
    /// </summary>
    internal static bool NeedsSession(IEnumerable<object> metadata) =>
        metadata.Any(one => one is IAuthorizeData) && !metadata.Any(one => one is IAllowAnonymous);
}
