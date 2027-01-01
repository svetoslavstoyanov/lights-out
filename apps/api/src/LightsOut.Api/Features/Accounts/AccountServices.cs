using LightsOut.Api.Features.Accounts.Contracts;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Services;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Features.Accounts;

public static class AccountServices
{
    /// <summary>
    /// Adds what works with accounts. From Identity, that is only the form in which names and addresses
    /// are compared: its tables come with <c>AppDbContext</c>, and nothing uses its <c>UserManager</c>.
    /// </summary>
    public static void AddAccounts(this IServiceCollection services) =>
        services
            .AddScoped<IAccountRepository, AccountRepository>()
            .AddScoped<IDisplayNameRepository, DisplayNameRepository>()
            .AddScoped<IEmailLinkRepository, EmailLinkRepository>()
            .AddScoped<ILoginAccounts, LoginAccounts>()
            .AddScoped<IAccountService, AccountService>()
            .AddScoped<IEmailLinkService, EmailLinkService>()
            .AddScoped<ISignUpService, SignUpService>()
            .AddScoped<IEmailConfirmationService, EmailConfirmationService>()
            .AddScoped<IPasswordResetService, PasswordResetService>()
            .AddScoped<IAccountEmailTry, AccountEmailTry>()
            .AddSingleton<IAccountEmails, AccountEmails>()
            .AddScoped<ICurrentPassword, CurrentPassword>()
            .AddScoped<IDisplayNameChangeService, DisplayNameChangeService>()
            .AddScoped<IPasswordChangeService, PasswordChangeService>()
            .AddScoped<IAccountDeletionService, AccountDeletionService>()
            .AddSingleton<ILookupNormalizer, UpperInvariantLookupNormalizer>();
}
