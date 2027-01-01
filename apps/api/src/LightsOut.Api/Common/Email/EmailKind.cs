namespace LightsOut.Api.Common.Email;

/// <summary>
/// One of the emails. Its texts in <c>apps/web/messages</c> are <c>email_{name}_subject</c> and
/// <c>email_{name}_text</c>.
/// </summary>
/// <param name="Name">Such as <c>confirm</c>. It is also what the logs call the email.</param>
/// <param name="Values">What its texts may show, besides <c>productName</c>, <c>productDomain</c> and <c>supportEmail</c>.</param>
public sealed record EmailKind(string Name, params string[] Values)
{
    /// <summary>"Confirm your email address", after a sign-up or a request for a new link.</summary>
    public static EmailKind Confirm { get; } = new("confirm", "displayName", "link");

    /// <summary>"You already have an account", after a sign-up with the address of a confirmed account.</summary>
    public static EmailKind AccountExists { get; } = new("account_exists", "logInLink", "resetLink");

    /// <summary>"Reset your password", after a reset request for a confirmed account.</summary>
    public static EmailKind PasswordReset { get; } = new("password_reset", "link");

    /// <summary>"Finish signing up", after a reset request for an unconfirmed account.</summary>
    public static EmailKind FinishSignUp { get; } = new("finish_sign_up", "signUpLink");

    /// <summary>"Your password was changed", after a reset or a change.</summary>
    public static EmailKind PasswordChanged { get; } = new("password_changed", "resetLink");

    /// <summary>"Your account was deleted", after a deletion.</summary>
    public static EmailKind AccountDeleted { get; } = new("account_deleted");

    /// <summary>Every email. A new one is added here, so that its texts are checked in all languages.</summary>
    public static IReadOnlyList<EmailKind> All { get; } =
        [Confirm, AccountExists, PasswordReset, FinishSignUp, PasswordChanged, AccountDeleted];
}
