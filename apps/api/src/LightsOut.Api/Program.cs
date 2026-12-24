using LightsOut.Api.Data;
using LightsOut.Api.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiSettings(ApiSettingsExtensions.IsDocumentBuild);
builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options.UseNpgsql(services.GetRequiredService<IOptions<ApiSettings>>().Value.DatabaseConnection));

var app = builder.Build();

app.Run();
