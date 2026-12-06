using LingvoGameOs.Db;
using LingvoGameOs.Shared.Services;
using LingvoGameOsWebApi.Models;
using Microsoft.AspNetCore.Mvc;

namespace LingvoGameOsWebApi.Controllers
{
    [ApiController]
    [Route("api/sessions")]
    public class SessionsController : ControllerBase
    {
        private readonly GameSessionService _sessions;

        public SessionsController(GameSessionService sessions)
        {
            _sessions = sessions;
        }

        [HttpGet("{sessionId:guid}")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> GetAsync(Guid sessionId)
        {
            var session = await _sessions.TryGetActiveAsync(sessionId);
            if (session is null)
                return NotFound();

            var user = session.User;
            if (user is null)
                return Ok(new { });

            return Ok(new GameSessionResponse(user.Id, user.Name, user.TotalPoints));
        }

        [HttpPost("{sessionId:guid}/points")]
        public async Task<IActionResult> AddPointsAsync(Guid sessionId, [FromBody] MissionPointsRequest request)
        {
            var status = await _sessions.RecordPointsAsync(sessionId, request.MissionId, request.Points, request.DeltaTime);
            return status switch
            {
                SessionPointsStatus.Recorded => Ok(new { }),
                SessionPointsStatus.Guest => StatusCode(StatusCodes.Status403Forbidden),
                _ => NotFound()
            };
        }
    }
}
