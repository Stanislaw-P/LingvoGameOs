using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using LingvoGameOs.Db;
using LingvoGameOs.Db.Models;
using LingvoGameOs.Helpers;
using LingvoGameOs.Models;
using LingvoGameOs.Shared.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LingvoGameOs.Controllers
{
    public class GameController : Controller
    {
        private const string GuestCookieName = "LingvoGameOs.Guest";
        IConfiguration _configuration;
        readonly IGamesRepository _gamesRepository;
        readonly UserManager<User> _userManager;
        readonly ISkillsLearningRepository _skillsLearningRepository;
        readonly IPlatformsRepository _platformsRepository;
        readonly ILanguageLevelsRepository _languageLevelsRepository;
        readonly LocalFileProvider _fileProvider;
        readonly IPendingGamesRepository _pendingGamesRepository;
        readonly ILogger<GameController> _logger;
        readonly IFavoriteGamesRepository _favoriteGamesRepository;
        readonly IFileStorage _fileStorage;
        readonly GameSessionService _sessionService;

        public GameController(
            IGamesRepository gamesRepository,
            UserManager<User> userManager,
            ISkillsLearningRepository skillsLearningRepository,
            IWebHostEnvironment appEnvironment,
            IPlatformsRepository platformsRepository,
            ILanguageLevelsRepository languageLevelsRepository,
            IPendingGamesRepository pendingGamesRepository,
            ILogger<GameController> logger,
            IConfiguration configuration,
            IFavoriteGamesRepository favoriteGamesRepository,
            IFileStorage fileStorage,
            GameSessionService sessionService)
        {
            _configuration = configuration;

            _gamesRepository = gamesRepository;
            _userManager = userManager;
            _skillsLearningRepository = skillsLearningRepository;
            _fileProvider = new LocalFileProvider(appEnvironment);
            _platformsRepository = platformsRepository;
            _languageLevelsRepository = languageLevelsRepository;
            _pendingGamesRepository = pendingGamesRepository;
            _logger = logger;
            _favoriteGamesRepository = favoriteGamesRepository;
            _fileStorage = fileStorage;
            _sessionService = sessionService;
        }

        public async Task<IActionResult> DetailsAsync(int idGame)
        {
            var existingGame = await _gamesRepository.TryGetByIdAsync(idGame);
            if (existingGame == null)
                return NotFound();

            var currentUser = await _userManager.GetUserAsync(User);
            var gameViewModel = new GameViewModel
            {
                Id = existingGame.Id,
                Title = existingGame.Title,
                Author = existingGame.Author,
                CoverImagePath = _fileStorage.GetPublicUrl(existingGame.CoverImagePath!),
                Description = existingGame.Description,
                Rules = existingGame.Rules,
                GameFilePath = _fileStorage.GetDownloadUrl(existingGame.GameFilePath!, existingGame.Title, ".msi"),
                GamePlatform = existingGame.GamePlatform,
                ImagesPaths = existingGame.ImagesPaths?.Select(_fileStorage.GetPublicUrl).ToList()!,
                VideoUrl = existingGame.VideoUrl,
                LanguageLevel = existingGame.LanguageLevel,
                PublicationDate = existingGame.PublicationDate,
                SkillsLearning = existingGame.SkillsLearning,
                AverageRaitingPlayers = existingGame.AverageRaitingPlayers,
                IsFavorite = await _favoriteGamesRepository.IsGameInFavoritesAsync(currentUser?.Id ?? "", existingGame.Id)
            };

            ViewBag.AuthorAvatarFullUrl = _fileStorage.GetPublicUrl(existingGame.Author.AvatarImgPath);
            return View(gameViewModel);
        }

        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> StartAsync(int idGame)
        {
            var existingGame = await _gamesRepository.TryGetByIdAsync(idGame);
            if (existingGame == null)
                return NotFound();

            ViewBag.GameId = idGame;
            ViewBag.GameTitle = existingGame.Title;

            if (existingGame.GameFolderName == null)
                existingGame.GameFolderName = "temp";

            string gameFolder = Constants.YandexCloudGameFolderPath;

            if (_configuration["ASPNETCORE_ENVIRONMENT"] == "Production")
                gameFolder = Constants.TimeWebCloudGameFolderPath;

            if (_configuration["ASPNETCORE_ENVIRONMENT"] == "Test")
                gameFolder = Constants.NosuCloudGameFolderPath;

            string runningScript = Path.Combine(gameFolder, existingGame.GameFolderName, "run.sh");
            _logger.LogInformation("Сформирован путь к скрипту запуска игры: {GameRunningScript}", runningScript);
            var currentUser = await _userManager.GetUserAsync(User);
            // Добавление игры в историю пользователя
            if (currentUser != null)
                await _gamesRepository.AddPlayerToGameHistoryAsync(existingGame, currentUser);
            var logData = new
            {
                GameId = idGame,
                UserId = currentUser?.Id ?? "Anonymous",
                UserIP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = Request.Headers.UserAgent.ToString(),
                RequestTime = DateTimeOffset.UtcNow,
            };

            if (!System.IO.File.Exists(runningScript))
            {
                _logger.LogError(
                    "Ошибка запуска игры. Отсутсвует скрипт запуска игры {@GameStartData}",
                    new
                    {
                        logData.GameId,
                        logData.UserId,
                        logData.UserIP,
                        logData.UserAgent,
                        logData.RequestTime,
                        GameRunningScript = runningScript,
                        ResponseStatusCode = 500,
                    }
                );

                ViewBag.GameUrl = null;
                return View();
            }

            var runningProcess = new ProcessStartInfo
            {
                FileName = "/bin/bash",
                Arguments = runningScript,
                WorkingDirectory = Path.GetDirectoryName(runningScript),
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            try
            {
                Process.Start(runningProcess);

                Guid? guestId = null;
                if (currentUser is null)
                {
                    guestId = Guid.TryParse(Request.Cookies[GuestCookieName], out var cookieId) && cookieId != Guid.Empty
                        ? cookieId
                        : Guid.NewGuid();

                    Response.Cookies.Append(GuestCookieName, guestId.Value.ToString(), new CookieOptions
                    {
                        HttpOnly = true,
                        Secure = Request.IsHttps,
                        SameSite = SameSiteMode.Lax,
                        MaxAge = TimeSpan.FromDays(1)
                    });
                }

                ViewBag.GameSessionId = await _sessionService.GetOrCreateAsync(existingGame.Id, currentUser?.Id, guestId);

                string? URL =
                    _configuration["ASPNETCORE_ENVIRONMENT"] == "Development"
                        ? _configuration["DEVELOPMENT_URL"]
                        : _configuration["PRODUCTION_URL"];

                if (string.IsNullOrWhiteSpace(URL))
                    URL = $"{Request.Scheme}://{Request.Host.Host}";

                URL = URL.TrimEnd('/');
                string gameUrl = $"{URL}:{existingGame.Port}";
                ViewBag.GameUrl = gameUrl;
                _logger.LogInformation("Сформирован URL игры: {GameUrl}", gameUrl);

                _logger.LogInformation($"SessionId={ViewBag.GameSessionId}");

                _logger.LogInformation(
                    "Запуск игры {@GameStartData}",
                    new
                    {
                        logData.GameId,
                        logData.UserId,
                        logData.UserIP,
                        logData.UserAgent,
                        logData.RequestTime,
                        ResponseStatusCode = 200,
                    }
                );

                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Ошибка запуска игры {@GameStartData}",
                    new
                    {
                        logData.GameId,
                        logData.UserId,
                        logData.UserIP,
                        logData.UserAgent,
                        logData.RequestTime,
                        ResponseStatusCode = 500,
                    }
                );

                return BadRequest("Error starting game: " + ex.Message);
            }
        }

        [Authorize]
        public async Task<IActionResult> UploadAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return RedirectToAction("Index", "Home");
            }

            if (await _userManager.IsEmailConfirmedAsync(user) == false)
            {
                return RedirectToAction("ConfirmEmail", "Account");
            }

            var skillLearnings = await _skillsLearningRepository.GetAllAsync();
            ViewBag.SkillsLearning = skillLearnings.Select(sl => sl.Name);
            return View();
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> UploadAsync([FromForm] AddGameViewModel gameViewModel)
        {
            if (gameViewModel.GamePlatform == "Desktop" && gameViewModel.UploadedGameFile == null)
                ModelState.AddModelError("", "Для Desktop игры файл игры (.msi) обязателен!");

            string? authorId = _userManager.GetUserId(User);
            var logData = new
            {
                UserId = authorId ?? "Anonymous",
                UserIP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = Request.Headers.UserAgent.ToString(),
            };
            try
            {
                if (ModelState.IsValid)
                {
                    // Получаем из БД выбранные скиллы и платформу
                    List<string>? selectedSkills = JsonSerializer.Deserialize<List<string>>(
                        gameViewModel.SkillsLearning
                    );
                    List<SkillLearning> skills =
                        await _skillsLearningRepository.GetExistingSkillsAsync(selectedSkills);
                    var platform = await _platformsRepository.GetExistingPlatformAsync(
                        gameViewModel.GamePlatform
                    );
                    var languageLvl = await _languageLevelsRepository.GetExistingLanguageLevelAsync(
                        gameViewModel.LanguageLevel
                    );

                    if (gameViewModel.UploadedGameFile != null) // Если файл загруженной игры не пустой, то она десктоп
                    {
                        PendingGame pendingGame = new PendingGame
                        {
                            Title = gameViewModel.Title,
                            Description = gameViewModel.Description,
                            Rules = gameViewModel.Rules,
                            AuthorId = authorId!,
                            DispatchDate = DateTimeOffset.UtcNow,
                            GamePlatform = platform!,
                            SkillsLearning = skills,
                            LanguageLevel = languageLvl!,
                            VideoUrl = gameViewModel.VideoUrl,
                            GameGitHubUrl = gameViewModel.GameGitHubUrl
                        };
                        await _pendingGamesRepository.AddAsync(pendingGame);

                        // Теперь можно использовать ID для сохранения файлов в соотв. директорию
                        string gameFileUrl = await _fileStorage.UploadGameFileAsync
                            (gameViewModel.UploadedGameFile,
                             pendingGame.Id,
                             Folders.PendingGames);

                        string coverImagePath = await _fileStorage.UploadGameFileAsync(
                            gameViewModel.CoverImage,
                            pendingGame.Id,
                            Folders.PendingGames);

                        List<string> imagesUrls = await _fileStorage.UploadGameFilesAsync(
                            gameViewModel.UploadedImages,
                            pendingGame.Id,
                            Folders.PendingGames);

                        pendingGame.CoverImagePath = coverImagePath ?? "/img/default-img.jpg";
                        pendingGame.ImagesPaths = imagesUrls;

                        // Если нужно обновить URL игры после сохранения файла
                        if (!string.IsNullOrEmpty(gameFileUrl))
                        {
                            await _pendingGamesRepository.ChangeGameUrlAsync(gameFileUrl, pendingGame);
                        }

                        // смена роли игрока на разработчика
                        await ChangeRolePlayerToDevAsync();

                        _logger.LogInformation(
                            "Загрузка игры на модерацию {@UploadGameData}",
                            new
                            {
                                logData.UserId,
                                logData.UserIP,
                                logData.UserAgent,
                                RequestTime = DateTimeOffset.UtcNow,
                                PendingGameId = pendingGame.Id,
                                PendingGamePlatform = pendingGame.GamePlatform.Name,
                                ResponseStatusCode = 200,
                            }
                        );
                        //Нужно как-нибудь оповестить пользователя об успешной заргузки игры
                        return Json(
                            new
                            {
                                success = true,
                                redirectUrl = Url.Action(
                                    "Index",
                                    "Profile",
                                    new { userId = authorId }
                                ),
                            }
                        );
                    }
                    else // Инача - игра веб
                    {
                        PendingGame pendingGame = new PendingGame
                        {
                            Title = gameViewModel.Title,
                            Description = gameViewModel.Description,
                            Rules = gameViewModel.Rules,
                            AuthorId = authorId!,
                            DispatchDate = DateTimeOffset.UtcNow,
                            GamePlatform = platform!,
                            SkillsLearning = skills,
                            LanguageLevel = languageLvl!,
                            VideoUrl = gameViewModel.VideoUrl,
                            GameGitHubUrl = gameViewModel.GameGitHubUrl
                        };
                        await _pendingGamesRepository.AddAsync(pendingGame);

                        string coverImagePath = await _fileStorage.UploadGameFileAsync(
                            gameViewModel.CoverImage,
                            pendingGame.Id,
                            Folders.PendingGames);

                        List<string> imagesUrls = await _fileStorage.UploadGameFilesAsync(
                            gameViewModel.UploadedImages,
                            pendingGame.Id,
                            Folders.PendingGames);

                        await _pendingGamesRepository.ChangeImagesAsync(
                            coverImagePath ?? "/img/default-img.jpg",
                            imagesUrls,
                            pendingGame
                        );

                        // смена роли игрока на разработчика
                        await ChangeRolePlayerToDevAsync();

                        _logger.LogInformation(
                            "Загрузка игры на модерацию {@UploadGameData}",
                            new
                            {
                                logData.UserId,
                                logData.UserIP,
                                logData.UserAgent,
                                RequestTime = DateTimeOffset.UtcNow,
                                PendingGameId = pendingGame.Id,
                                PendingGamePlatform = pendingGame.GamePlatform.Name,
                                ResponseStatusCode = 200,
                            }
                        );
                        //Нужно как-нибудь оповестить пользователя об успешной заргузки игры
                        return Json(
                            new
                            {
                                success = true,
                                redirectUrl = Url.Action(
                                    "Index",
                                    "Profile",
                                    new { userId = authorId }
                                ),
                            }
                        );
                    }
                }

                // Нужно чтобы отобразить список скиллов из БД для игры
                var skillLearnings = await _skillsLearningRepository.GetAllAsync();
                ViewBag.SkillsLearning = skillLearnings.Select(sl => sl.Name);

                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return StatusCode(422, new
                {
                    success = false,
                    message = "Ошибки валидации",
                    errors
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Ошибка загрузки игры на модерацию {@UploadGameData}",
                    new
                    {
                        logData.UserId,
                        logData.UserIP,
                        logData.UserAgent,
                        RequestTime = DateTimeOffset.UtcNow,
                        ResponseStatusCode = 500,
                    }
                );
                return StatusCode(500, new { error = ex.Message });
            }
        }

        // смена роли игрока на разработчика
        private async Task ChangeRolePlayerToDevAsync()
        {
            var currentUser = await _userManager.GetUserAsync(User);
            if (currentUser != null)
            {
                // если есть роль игрока, то удаляю ее
                if (await _userManager.IsInRoleAsync(currentUser, Constants.PlayerRoleName))
                {
                    await _userManager.RemoveFromRoleAsync(currentUser, Constants.PlayerRoleName);
                }
                // если нет роли разработчика, то добавляю ее
                if (!await _userManager.IsInRoleAsync(currentUser, Constants.DevRoleName))
                {
                    await _userManager.AddToRoleAsync(currentUser, Constants.DevRoleName);
                }
            }
        }
    }
}
