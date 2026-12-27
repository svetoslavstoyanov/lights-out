using LightsOut.Api.Data;

namespace LightsOut.Api.Accounts;

public static class AccountServices
{
    /// <summary>Adds Identity's storage and checks of accounts, without its sign-in, roles and tokens.</summary>
    public static void AddAccounts(this IServiceCollection services) =>
        services
            .AddSingleton<EmailLinks>()
            .AddSingleton<AccountEmails>()
            .AddScoped<SignUps>()
            .AddScoped<EmailConfirmations>()
            .AddScoped<PasswordResets>()
            .AddIdentityCore<Account>(options =>
            {
                options.User.AllowedUserNameCharacters =
                    "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
                options.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<AppDbContext>();
}
