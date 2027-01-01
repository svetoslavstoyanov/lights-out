namespace LightsOut.Api.Features.Status.Services;

public interface IStatusService
{
    Task<StatusReport> GetReportAsync();
}
