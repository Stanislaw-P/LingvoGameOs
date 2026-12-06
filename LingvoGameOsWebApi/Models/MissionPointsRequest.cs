using Newtonsoft.Json;

namespace LingvoGameOsWebApi.Models
{
    public record MissionPointsRequest(
        [property: JsonRequired] int MissionId,
        [property: JsonRequired] int Points,
        [property: JsonRequired] long DeltaTime);
}
