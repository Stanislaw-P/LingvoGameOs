namespace LingvoGameOsWebApi.Models
{
    public record GameScoreRequest(Guid gameSessionId, int score);
}
