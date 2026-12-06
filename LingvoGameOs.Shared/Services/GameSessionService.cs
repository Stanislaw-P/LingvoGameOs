using LingvoGameOs.Db;
using LingvoGameOs.Db.Models;

namespace LingvoGameOs.Shared.Services
{
    public class GameSessionService
    {
        private static readonly TimeZoneInfo MoscowTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow");
        private readonly IGameSessionRepository _sessionRepository;
        private readonly TimeProvider _clock;

        public GameSessionService(IGameSessionRepository sessionRepository, TimeProvider clock)
        {
            _sessionRepository = sessionRepository;
            _clock = clock;
        }

        public Task<Guid> GetOrCreateAsync(int gameId, string? userId, Guid? guestId)
        {
            var now = _clock.GetUtcNow();
            return _sessionRepository.GetOrCreateAsync(new GameSession
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                GuestId = guestId,
                GameId = gameId,
                CreatedAt = now,
                SessionDate = GetMoscowDate(now)
            });
        }

        public Task<GameSession?> TryGetActiveAsync(Guid id) =>
            _sessionRepository.TryGetActiveAsync(id, GetMoscowDate(_clock.GetUtcNow()));

        public Task<(SessionLinkStatus Status, Guid SessionId)> LinkUserAsync(Guid sessionId, string userId) =>
            _sessionRepository.LinkUserAsync(sessionId, GetMoscowDate(_clock.GetUtcNow()), userId);

        public Task<SessionPointsStatus> RecordPointsAsync(Guid sessionId, int missionId, int points, long deltaTime)
        {
            var now = _clock.GetUtcNow();
            return _sessionRepository.RecordPointsAsync(new SessionStat
            {
                SessionId = sessionId,
                MissionId = missionId,
                RecordedAt = now,
                Points = points,
                DeltaTime = deltaTime
            }, GetMoscowDate(now));
        }

        private static DateOnly GetMoscowDate(DateTimeOffset utcTime) =>
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcTime, MoscowTimeZone).DateTime);
    }
}
