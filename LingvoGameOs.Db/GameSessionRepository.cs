using LingvoGameOs.Db.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LingvoGameOs.Db
{
    public class GameSessionRepository : IGameSessionRepository
    {
        private readonly DatabaseContext _context;

        public GameSessionRepository(DatabaseContext context)
        {
            _context = context;
        }

        public async Task<Guid> GetOrCreateAsync(GameSession session)
        {
            var sessions = _context.GameSessions
                .Where(existing => existing.GameId == session.GameId && existing.SessionDate == session.SessionDate);
            sessions = session.UserId is null
                ? sessions.Where(existing => existing.UserId == null && existing.GuestId == session.GuestId)
                : sessions.Where(existing => existing.UserId == session.UserId);

            var existingId = await sessions.Select(existing => (Guid?)existing.Id).SingleOrDefaultAsync();
            if (existingId.HasValue)
                return existingId.Value;

            // The unique indexes resolve concurrent launches of the same session.
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "GameSessions" ("Id", "UserId", "GuestId", "GameId", "CreatedAt", "SessionDate")
                VALUES ({session.Id}, {session.UserId}, {session.GuestId}, {session.GameId}, {session.CreatedAt}, {session.SessionDate})
                ON CONFLICT DO NOTHING
                """);

            return await sessions.Select(existing => existing.Id).SingleAsync();
        }

        public Task<GameSession?> TryGetActiveAsync(Guid id, DateOnly sessionDate)
        {
            return _context.GameSessions
                .AsNoTracking()
                .Include(session => session.User)
                .FirstOrDefaultAsync(session => session.Id == id && session.SessionDate == sessionDate);
        }

        public async Task<(SessionLinkStatus Status, Guid SessionId)> LinkUserAsync(
            Guid sessionId, DateOnly sessionDate, string userId)
        {
            var activeSession = _context.GameSessions
                .Where(session => session.Id == sessionId && session.SessionDate == sessionDate);

            try
            {
                var linked = await activeSession.Where(session => session.UserId == null)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(session => session.UserId, userId)
                        .SetProperty(session => session.GuestId, (Guid?)null));
                if (linked == 1)
                    return (SessionLinkStatus.Linked, sessionId);
            }
            catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // The player already has a session for this game today. Retire the guest session.
                var existingIds = await _context.Database.SqlQuery<Guid>($"""
                    DELETE FROM "GameSessions" AS guest
                    USING "GameSessions" AS player
                    WHERE guest."Id" = {sessionId} AND guest."SessionDate" = {sessionDate}
                      AND guest."UserId" IS NULL AND player."UserId" = {userId}
                      AND player."GameId" = guest."GameId" AND player."SessionDate" = guest."SessionDate"
                    RETURNING player."Id"
                    """).ToListAsync();
                if (existingIds.Count == 1)
                    return (SessionLinkStatus.Linked, existingIds[0]);
            }

            var session = await activeSession.Select(session => new { session.UserId }).SingleOrDefaultAsync();
            if (session is null)
                return (SessionLinkStatus.NotFound, Guid.Empty);

            return session.UserId == userId
                ? (SessionLinkStatus.Linked, sessionId)
                : (SessionLinkStatus.LinkedToAnotherUser, Guid.Empty);
        }

        public async Task<SessionPointsStatus> RecordPointsAsync(SessionStat stat, DateOnly sessionDate)
        {
            // The balance and the attempt are written in one atomic statement.
            var result = await _context.Database.SqlQuery<int>($"""
                WITH active AS (
                    SELECT "Id", "UserId" FROM "GameSessions"
                    WHERE "Id" = {stat.SessionId} AND "SessionDate" = {sessionDate}
                ), credited AS (
                    UPDATE "AspNetUsers" AS player
                    SET "TotalPoints" = player."TotalPoints" + {stat.Points}
                    FROM active
                    WHERE player."Id" = active."UserId"
                    RETURNING active."Id"
                ), recorded AS (
                    INSERT INTO "SessionStats" ("SessionId", "MissionId", "RecordedAt", "Points", "DeltaTime")
                    SELECT "Id", {stat.MissionId}, {stat.RecordedAt}, {stat.Points}, {stat.DeltaTime}
                    FROM credited
                    RETURNING "Id"
                )
                SELECT CASE
                    WHEN EXISTS (SELECT 1 FROM recorded) THEN {(int)SessionPointsStatus.Recorded}
                    WHEN EXISTS (SELECT 1 FROM active WHERE "UserId" IS NULL) THEN {(int)SessionPointsStatus.Guest}
                    ELSE {(int)SessionPointsStatus.NotFound}
                END AS "Value"
                """).ToListAsync();

            return (SessionPointsStatus)result.Single();
        }
    }
}
