using System.Net;

namespace LightsOut.Api.Common.Security;

/// <summary>Writes the security records, except those of a reached limit.</summary>
public interface ISecurityRecorder
{
    /// <summary>
    /// Adds a record to the database context of the request, so it is saved or undone together with the
    /// changes of the caller.
    /// </summary>
    void Add(SecurityRecordType type, IPAddress ipAddress, Guid? accountId = null);
}
