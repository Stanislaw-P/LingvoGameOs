using LingvoGameOs.Db.Models;

namespace LingvoGameOs.Db
{
    public interface IGameSessionRepository
    {
        Task<Guid> GetOrCreateAsync(GameSession session);
        Task<GameSession?> TryGetActiveAsync(Guid id, DateOnly sessionDate);
        Task<int?> AddScoreAsync(Guid gameSessionId, int score);
    }
}
