namespace LightsOut.Api.Email;

/// <summary>
/// One of the emails. Its texts in <c>apps/web/messages</c> are <c>email_{name}_subject</c> and
/// <c>email_{name}_text</c>.
/// </summary>
/// <param name="Name">Such as <c>confirm</c>. It is also what the logs call the email.</param>
/// <param name="Values">What its texts may show, besides <c>productName</c>, <c>productDomain</c> and <c>supportEmail</c>.</param>
public sealed record EmailKind(string Name, params string[] Values)
{
    /// <summary>Every email. A new one is added here, so that its texts are checked in all languages.</summary>
    public static IReadOnlyList<EmailKind> All { get; } = [];
}
