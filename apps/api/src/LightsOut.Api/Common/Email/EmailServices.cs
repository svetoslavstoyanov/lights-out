using LightsOut.Api.Common.Settings;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Common.Email;

public static class EmailServices
{
    public static void AddEmails(this IServiceCollection services)
    {
        services.AddSingleton<EmailLimits>();
        services.AddSingleton<EmailJobs>();
        services.AddSingleton<EmailSender>();
        services.AddSingleton(provider => new EmailTexts(
            provider.GetRequiredService<IOptions<ApiSettings>>().Value, EmailKind.All, EmailTexts.ReadFiles()));
        services.AddHostedService<EmailService>();
    }
}
