namespace LightsOut.Api.Common.Cleanup;

/// <summary>Deletes old data of one feature, or of one kind.</summary>
public interface ICleanup
{
    /// <summary>
    /// Deletes what is old at this time. Every deletion is one statement with its condition and a
    /// transaction of its own, so a row that changes at the same moment is checked again and stays if it
    /// is no longer old.
    /// </summary>
    Task DeleteOldAsync(DateTimeOffset now, CancellationToken cancel);
}
