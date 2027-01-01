using LightsOut.Api.Features.Status.Repositories;
using LightsOut.Api.Features.Status.Services;

namespace LightsOut.Api.Features.Status;

public static class StatusServices
{
    public static void AddStatus(this IServiceCollection services)
    {
        services.AddSingleton<IStatusRepository, StatusRepository>();
        services.AddSingleton<IStatusService, StatusService>();
    }
}
