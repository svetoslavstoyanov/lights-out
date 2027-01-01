using LightsOut.Api.Common.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace LightsOut.Api.Data;

public static class DatabaseServices
{
    public static void AddDatabase(this IServiceCollection services)
    {
        services.AddDbContextFactory<AppDbContext>((provider, options) =>
            options
                .UseNpgsql(provider.GetRequiredService<IOptions<ApiSettings>>().Value.DatabaseConnection)
                // One line for each request is enough, not one for each query too.
                .ConfigureWarnings(events => events.Log((RelationalEventId.CommandExecuted, LogLevel.Debug))));
        services.AddScoped<ITransactions, Transactions>();
    }
}
