using LingvoGameOs.Db;
using LingvoGameOs.Shared.Services;
using LingvoGameOsWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LingvoGameOsWebApi.Controllers
{
    [ApiController]
    [Route("api/score")]
    public class ScoreController : Controller
    {
        // Максимум баллов за одно начисление (защита от инфляции и overflow)
        const int MaxScorePerRequest = 1000;

        readonly IGameSessionRepository _sessionRepository;
        readonly GameSessionService _sessions;

        public ScoreController(
            IGameSessionRepository sessionRepository,
            GameSessionService sessions)
        {
            _sessionRepository = sessionRepository;
            _sessions = sessions;
        }

        [HttpPost]
        [EnableRateLimiting("score")]
        public async Task<IActionResult> AddScoreAsync([FromBody] GameScoreRequest request)
        {
            if (request.score <= 0 || request.score > MaxScorePerRequest)
                return BadRequest($"Количество баллов должно быть от 1 до {MaxScorePerRequest}");

            var existingSession = await _sessions.TryGetActiveAsync(request.gameSessionId);
            if (existingSession == null)
            {
                return NotFound("Активная игровая сессия не найдена");
            }

            if (existingSession.UserId is null)
                return StatusCode(StatusCodes.Status403Forbidden);

            if (existingSession.Used)
            {
                // сессия одноразовая: повторное начисление по той же сессии запрещено
                return Conflict("Сессия уже использована для начисления баллов");
            }

            // Полностью атомарно: захват сессии (Used=false→true) и инкремент одним statement'ом
            var updated = await _sessionRepository.AddScoreAsync(request.gameSessionId, request.score);
            if (updated == null)
            {
                return Conflict("Сессия уже использована для начисления баллов");
            }


            return Ok(new { UserId = existingSession.UserId, NewTotalPoints = updated.Value });
        }
    }
}
