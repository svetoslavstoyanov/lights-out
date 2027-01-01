using LightsOut.Api.Data;
using LightsOut.Api.Features.Sessions.Entities;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Features.Sessions.Repositories;

public sealed class SessionRepository(AppDbContext database) : ISessionRepository
{
    public void Add(byte[] keyHash, Guid accountId, bool stayLoggedIn, DateTimeOffset now) =>
        database.Sessions.Add(new Session
        {
            KeyHash = keyHash,
            AccountId = accountId,
            StayLoggedIn = stayLoggedIn,
            StartedAt = now,
            LastActivityAt = now,
        });

    // Not tracked, like the locked one below: every private request reads its session first, and a context
    // that kept it would give the locked session those old values.
    public async Task<SessionState?> FindAsync(byte[] keyHash) =>
        ToState(await database.Sessions.AsNoTracking().SingleOrDefaultAsync(one => one.KeyHash == keyHash));

    public async Task<SessionState?> LockAsync(byte[] keyHash, Guid accountId) =>
        ToState(await database.Sessions
            .FromSql($"""SELECT * FROM "Sessions" WHERE "KeyHash" = {keyHash} AND "AccountId" = {accountId} FOR UPDATE""")
            .AsNoTracking()
            .SingleOrDefaultAsync());

    public Task SetLastActivityAsync(byte[] keyHash, DateTimeOffset now, DateTimeOffset before) =>
        database.Sessions.Where(one => one.KeyHash == keyHash && one.LastActivityAt < before)
            .ExecuteUpdateAsync(set => set.SetProperty(one => one.LastActivityAt, now));

    public async Task<Guid?> DeleteAsync(byte[] keyHash)
    {
        var ended = await database.Database
            .SqlQuery<Guid?>($"""DELETE FROM "Sessions" WHERE "KeyHash" = {keyHash} RETURNING "AccountId" AS "Value" """)
            .ToListAsync();
        return ended.SingleOrDefault();
    }

    public Task DeleteAllAsync(Guid accountId) =>
        database.Sessions.Where(one => one.AccountId == accountId).ExecuteDeleteAsync();

    private static SessionState? ToState(Session? session) =>
        session is null ? null : new(session.AccountId, session.StayLoggedIn, session.LastActivityAt);
}
