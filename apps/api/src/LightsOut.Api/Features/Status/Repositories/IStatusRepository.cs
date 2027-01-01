namespace LightsOut.Api.Features.Status.Repositories;

public interface IStatusRepository
{
    /// <summary>Asks the database something simple, and fails if it does not answer.</summary>
    Task QueryAsync(CancellationToken cancel);
}
