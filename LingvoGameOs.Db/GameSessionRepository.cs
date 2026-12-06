using LingvoGameOs.Db.Models;
using Microsoft.EntityFrameworkCore;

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
                INSERT INTO "GameSessions" ("Id", "UserId", "GuestId", "GameId", "CreatedAt", "SessionDate", "Used")
                VALUES ({session.Id}, {session.UserId}, {session.GuestId}, {session.GameId}, {session.CreatedAt}, {session.SessionDate}, FALSE)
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

        public async Task<int?> AddScoreAsync(Guid gameSessionId, int score)
        {
            // The existing score endpoint awards points once per session.
            var totals = await _context.Database.SqlQuery<int>($"""
                WITH claimed AS (
                    UPDATE "GameSessions"
                    SET "Used" = TRUE
                    WHERE "Id" = {gameSessionId} AND "Used" = FALSE AND "UserId" IS NOT NULL
                    RETURNING "UserId"
                )
                UPDATE "AspNetUsers" AS player
                SET "TotalPoints" = player."TotalPoints" + {score}
                FROM claimed
                WHERE player."Id" = claimed."UserId"
                RETURNING player."TotalPoints"
                """).ToListAsync();

            return totals.Count == 0 ? null : totals[0];
        }
    }
}