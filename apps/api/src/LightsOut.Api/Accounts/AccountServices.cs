using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Contracts;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Accounts;

public static class AccountServices
{
    /// <summary>
    /// Adds what works with accounts. From Identity, that is only the form in which names and addresses
    /// are compared: its tables come with <c>AppDbContext</c>, and nothing uses its <c>UserManager</c>.
    /// </summary>
    public static void AddAccounts(this IServiceCollection services) =>
        services
            .AddScoped<ILoginAccounts, LoginAccounts>()
            .AddSingleton<EmailLinks>()
            .AddSingleton<AccountEmails>()
            .AddScoped<DisplayNames>()
            .AddScoped<SignUps>()
            .AddScoped<EmailConfirmations>()
            .AddScoped<PasswordResets>()
            .AddScoped<CurrentPassword>()
            .AddScoped<DisplayNameChanges>()
            .AddScoped<PasswordChanges>()
            .AddScoped<AccountDeletions>()
            .AddSingleton<ILookupNormalizer, UpperInvariantLookupNormalizer>();
}
