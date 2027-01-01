using System.Net;
using LightsOut.Api.Data;

namespace LightsOut.Api.Common.Security;

/// <summary>No other code makes a security record.</summary>
public sealed class SecurityRecorder(AppDbContext database, TimeProvider time) : ISecurityRecorder
{
    public void Add(SecurityRecordType type, IPAddress ipAddress, Guid? accountId = null) =>
        database.SecurityRecords.Add(new SecurityRecord
        {
            Type = type,
            At = time.GetUtcNow(),
            IpAddress = ipAddress,
            AccountId = accountId,
        });
}
