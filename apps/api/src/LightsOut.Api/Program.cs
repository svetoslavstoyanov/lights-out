using LightsOut.Api.Accounts;
using LightsOut.Api.Cleanup;
using LightsOut.Api.Data;
using LightsOut.Api.Email;
using LightsOut.Api.Errors;
using LightsOut.Api.Logging;
using LightsOut.Api.OpenApi;
using LightsOut.Api.Passwords;
using LightsOut.Api.Security;
using LightsOut.Api.Sessions;
using LightsOut.Api.Settings;
using LightsOut.Api.Status;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddLogs();
builder.Services.AddApiErrors();
builder.Services.AddApiSettings(ApiSettingsExtensions.IsDocumentBuild);
builder.Services.AddApiDocument();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddVisitorAddress();
builder.Services.AddConnectionLimits();
builder.Services.AddSingleton<AccountLimits>();
builder.Services.AddSingleton<LoginLock>();
builder.Services.AddEmails();
builder.Services.AddPasswords();
builder.Services.AddAccounts();
builder.Services.AddSessions();
builder.Services.AddDbContextFactory<AppDbContext>((services, options) =>
    options
        .UseNpgsql(services.GetRequiredService<IOptions<ApiSettings>>().Value.DatabaseConnection)
        // One line for each request is enough, not one for each query too.
        .ConfigureWarnings(events => events.Log((RelationalEventId.CommandExecuted, LogLevel.Debug))));
builder.Services.AddSingleton<DatabaseCheck>();
// After the emails, because .NET stops the last service first and the emails use all the time that is left.
builder.Services.AddHostedService<CleanupService>();
builder.Services.AddHostedService<LimitCleanup>();

var app = builder.Build();

app.UseVisitorAddress();
app.UseRequestLog();
app.UseApiErrors();
app.UseSessions();
app.UseAccountLimits();

var api = app.MapApiGroup();
api.MapStatus();
api.MapAccounts();
api.MapSessions();

app.Run();
