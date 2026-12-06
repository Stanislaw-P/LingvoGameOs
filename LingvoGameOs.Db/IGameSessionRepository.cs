using LingvoGameOs.Db.Models;

namespace LingvoGameOs.Db
{
    public interface IGameSessionRepository
    {
        Task<Guid> GetOrCreateAsync(GameSession session);
        Task<GameSession?> TryGetActiveAsync(Guid id, DateOnly sessionDate);
        Task<(SessionLinkStatus Status, Guid SessionId)> LinkUserAsync(Guid sessionId, DateOnly sessionDate, string userId);
        Task<SessionPointsStatus> RecordPointsAsync(SessionStat stat, DateOnly sessionDate);
    }

    public enum SessionLinkStatus
    {
        NotFound,
        Linked,
        LinkedToAnotherUser
    }

    public enum SessionPointsStatus
    {
        NotFound,
        Recorded,
        Guest
    }
}
