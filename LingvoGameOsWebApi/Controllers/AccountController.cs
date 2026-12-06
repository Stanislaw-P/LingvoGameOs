using System.ComponentModel.DataAnnotations;
using LingvoGameOs.Db;
using LingvoGameOs.Db.Models;
using LingvoGameOs.Shared.Services;
using LingvoGameOsWebApi.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Newtonsoft.Json;

namespace LingvoGameOsWebApi.Controllers
{
    [ApiController]
    [Route("api/account")]
    public class AccountController : ControllerBase
    {
        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;
        private readonly GameSessionService _sessions;

        public AccountController(UserManager<User> userManager, SignInManager<User> signInManager, GameSessionService sessions)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _sessions = sessions;
        }

        [HttpPost("login")]
        [EnableRateLimiting("login")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<ActionResult<SessionLoginResponse>> LoginAsync([FromBody] SessionLoginRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Login);
            if (user is null)
            {
                _userManager.PasswordHasher.VerifyHashedPassword(DummyUser, DummyPasswordHash, request.Password);
                return Unauthorized(new { });
            }

            var signIn = await _signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: false);
            if (!signIn.Succeeded)
                return Unauthorized(new { });

            var (status, sessionId) = await _sessions.LinkUserAsync(request.SessionId, user.Id);
            return status switch
            {
                SessionLinkStatus.Linked => Ok(new SessionLoginResponse(sessionId, user.Id, user.Name, user.TotalPoints)),
                SessionLinkStatus.LinkedToAnotherUser => Conflict(),
                _ => NotFound()
            };
        }

        // Do the password hashing work for unknown emails as well.
        private static readonly User DummyUser = new();
        private static readonly string DummyPasswordHash =
            new PasswordHasher<User>().HashPassword(DummyUser, Guid.NewGuid().ToString());
    }

    public record SessionLoginRequest(
        [property: JsonRequired] Guid SessionId,
        [RequiredAttribute] string Login,
        [RequiredAttribute] string Password);
}
