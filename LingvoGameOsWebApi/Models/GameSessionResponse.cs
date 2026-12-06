namespace LingvoGameOsWebApi.Models
{
    public record GameSessionResponse(string UserId, string Name, int Points);
    public record SessionLoginResponse(Guid SessionId, string UserId, string Name, int Points);
}
