using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using System.Diagnostics;
using System.Numerics;
using TreeLightsWeb.BackgroundTaskManagement;
using TreeLightsWeb.Extensions;
using TreeLightsWeb.Models;
using TreeLightsWeb.Settings;
using WLEDInterface;

namespace TreeLightsWeb.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly IWledClientTaskManager<WledTreeClient> _treeTaskManager;
        private readonly TreePatterns _treePatterns;
        private readonly WledTreeClient _treeClient;
        private readonly NowPlaying _nowPlaying;
        private readonly TreeSettingsService _settings;

        public HomeController(ILogger<HomeController> logger, IWebHostEnvironment webHostEnvironment, IWledClientTaskManager<WledTreeClient> treeTaskManager, TreePatterns treePatterns, WledTreeClient treeClient,
                              NowPlaying nowPlaying, TreeSettingsService settings)
        {
            _logger = logger;
            _webHostEnvironment = webHostEnvironment;
            _treeTaskManager = treeTaskManager;
            _treePatterns = treePatterns;
            _treeClient = treeClient;
            _nowPlaying = nowPlaying;
            _settings = settings;
        }

        /// <summary>The animations to choose from, and what's playing (which the page keeps up to date).</summary>
        public IActionResult Index()
        {
            var showcaseCount = TreePatterns.ShowcaseEffects.Count(e => !_settings.ShowcaseExcluded.Contains(e.Name));
            return View(new HomePageModel(TreePatterns.Catalogue, TreePatterns.Catalogue.ToDictionary(a => a.Name, a => _treePatterns.LightColours(a.Name)),
                                          _nowPlaying.State, _settings.Message, _settings.ShowcaseSecondsEach,
                                          showcaseCount == 0 ? TreePatterns.ShowcaseEffects.Count : showcaseCount, _settings.ActivePaletteName));
		}

        public sealed record PlayRequest(string Name, string? Text);

        /// <summary>Plays an animation (for the home page), and returns what's playing once it's started.</summary>
        [HttpPost]
        public async Task<IActionResult> Play([FromBody] PlayRequest request)
        {
            var animation = TreePatterns.FindAnimation(request.Name);
            if (animation == null || _treePatterns.AnimationNamed(animation.Name) == null)
            {
                return BadRequest($"There's no animation called {request.Name} to play.");
            }
            return Json(await PlayAnimation(animation.Name, request.Text));
        }

        /// <summary>Stops whatever's playing (for the home page), and returns what's playing then (nothing).</summary>
        [HttpPost]
        public async Task<IActionResult> Stop()
        {
            return Json(await _nowPlaying.Stop());
        }

        /// <summary>Skips to the next animation in the Showcase (starting the Showcase paused if it isn't running).</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public Task<IActionResult> SkipShowcase() => StepShowcase(forward: true);

        /// <summary>Advances to the next animation in the Showcase (starting the Showcase paused if it isn't running).</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public Task<IActionResult> NextShowcase() => StepShowcase(forward: true);

        /// <summary>Goes back to the previous animation in the Showcase (starting the Showcase paused if it isn't running).</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public Task<IActionResult> PreviousShowcase() => StepShowcase(forward: false);

        /// <summary>Pauses the Showcase so it keeps playing the current animation with no timer.</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult PauseShowcase()
        {
            _treePatterns.SetShowcasePaused(true);
            return Json(_nowPlaying.State);
        }

        /// <summary>Unpauses the Showcase to re-introduce the timer.</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult UnpauseShowcase()
        {
            _treePatterns.SetShowcasePaused(false);
            return Json(_nowPlaying.State);
        }

        /// <summary>
        /// Speeds up what's playing (in the Showcase, the effect it's showing) by the step set on the Configuration page,
        /// and saves its new speed there.
        /// </summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult SpeedUpEffect() => StepEffectSpeed(faster: true);

        /// <summary>
        /// Slows down what's playing (in the Showcase, the effect it's showing) by the step set on the Configuration page,
        /// and saves its new speed there.
        /// </summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult SpeedDownEffect() => StepEffectSpeed(faster: false);

        private IActionResult StepEffectSpeed(bool faster)
        {
            var state = _nowPlaying.State;
            var name = state.Showcase?.Name ?? state.Name;
            if (name == null)
            {
                return BadRequest("Nothing's playing, so there's no effect to change the speed of.");
            }
            var animation = TreePatterns.SpeedAnimations.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (animation == null)
            {
                return BadRequest($"{state.Showcase?.Label ?? state.Label ?? name}'s speed can't be changed.");
            }
            var speed = _settings.StepAnimationSpeed(animation.Name, faster);
            return Json(new { animation.Name, animation.Label, Speed = speed, NowPlaying = state });
        }

        private async Task<IActionResult> StepShowcase(bool forward)
        {
            if (await _treePatterns.TryStepShowcaseAsync(forward))
            {
                return Json(_nowPlaying.State);
            }
            var animation = TreePatterns.FindAnimation(nameof(Showcase))!;
            var state = await _nowPlaying.Play(animation.Name, animation.Label,
                (client, ct) => _treePatterns.Showcase(client, ct, startPaused: true, stepDirection: forward ? 1 : -1));
            return Json(state);
        }

        /// <summary>What's playing on the tree.</summary>
        [HttpGet]
        public IActionResult CurrentlyPlaying()
        {
            return Json(_nowPlaying.State);
        }

        private Task<NowPlayingState> PlayAnimation(string name, string? text = null)
        {
            var animation = TreePatterns.FindAnimation(name)!;
            return _nowPlaying.Play(animation.Name, animation.Label, _treePatterns.AnimationNamed(animation.Name, text)!);
        }

        private async Task<IActionResult> PlayAndReturn(string name, string? text = null)
        {
            await PlayAnimation(name, text);
            return RedirectToAction("Index");
        }

        /// <summary>The Song Light Show page: pick a song and its video plays, with the lights playing along in time.</summary>
        public IActionResult SongShow(string? song)
        {
            ViewData["Song"] = song;
            return View();
        }

        /// <summary>What the Song Light Show's page was before it had more songs than Six.</summary>
        public IActionResult Six() => RedirectToAction(nameof(SongShow), new { song = "six" });
		public IActionResult Tree()
		{
			return PartialView();
        }

        public async Task<IActionResult> ReconnectToTree()
        {
            await _treeTaskManager.Reconnect();
            return RedirectToAction("Index");
        }
        public IActionResult IsTreeConnected()
        {
            var isConnected = _treeClient.IsConnected;
            return new ContentResult() { Content = isConnected.ToString(), ContentType = "text/plain", StatusCode = StatusCodes.Status200OK };
        }
        public async Task<IActionResult> StopAnimation()
        {
            await _nowPlaying.Stop();
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> RestoreTreeState()
        {
            await _treeTaskManager.RestoreState();
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> TurnOff()
        {
            await _treeTaskManager.TurnOff();
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> RebootTree()
        {
            await _treeTaskManager.Reboot();
            return RedirectToAction("Index");
        }
        public Task<IActionResult> Contagion() => PlayAndReturn(nameof(Contagion));
        /// <summary>Starts the Song Light Show (as the page does when its video starts), if it isn't already playing.</summary>
        public async Task<IActionResult> StartSyncMusic(string id)
        {
            if (_nowPlaying.State.Name != nameof(SongShow))
            {
                var animation = TreePatterns.FindAnimation(nameof(SongShow))!;
                await _nowPlaying.Play(animation.Name, animation.Label, _treePatterns.SongShow);
            }
            return StatusCode(StatusCodes.Status200OK);
        }
        public Task<IActionResult> RotateDynamic() => PlayAndReturn(nameof(RotateDynamic));
        public Task<IActionResult> RotateAroundAxis() => PlayAndReturn(nameof(RotateAroundAxis));
        public Task<IActionResult> Snake() => PlayAndReturn(nameof(Snake));
        public Task<IActionResult> Balls() => PlayAndReturn(nameof(Balls));

        public Task<IActionResult> SweepPlanes() => PlayAndReturn(nameof(SweepPlanes));

        public Task<IActionResult> Binary() => PlayAndReturn(nameof(Binary));

        public Task<IActionResult> Showcase() => PlayAndReturn(nameof(Showcase));
        public Task<IActionResult> ColourSpiral() => PlayAndReturn(nameof(ColourSpiral));
        public Task<IActionResult> CandyCane() => PlayAndReturn(nameof(CandyCane));
        public Task<IActionResult> Lighthouse() => PlayAndReturn(nameof(Lighthouse));
        public Task<IActionResult> Plasma() => PlayAndReturn(nameof(Plasma));
        public Task<IActionResult> Fire() => PlayAndReturn(nameof(Fire));
        public Task<IActionResult> Ripples() => PlayAndReturn(nameof(Ripples));
        public Task<IActionResult> SpinningCube() => PlayAndReturn(nameof(SpinningCube));
        public Task<IActionResult> Lightning() => PlayAndReturn(nameof(Lightning));
        public Task<IActionResult> Snowfall() => PlayAndReturn(nameof(Snowfall));
        public Task<IActionResult> OrbitingSun() => PlayAndReturn(nameof(OrbitingSun));
        public Task<IActionResult> SloshingLiquid() => PlayAndReturn(nameof(SloshingLiquid));
        public Task<IActionResult> Fairies() => PlayAndReturn(nameof(Fairies));
        public Task<IActionResult> Fireworks() => PlayAndReturn(nameof(Fireworks));
        /// <summary>What Fireworks was called before it replaced the classic Fireworks (kept for anything that still calls it).</summary>
        public Task<IActionResult> ParticleFireworks() => PlayAndReturn(nameof(Fireworks));
        public Task<IActionResult> LavaLamp() => PlayAndReturn(nameof(LavaLamp));

        /// <summary>Shows the text (or the palette's message) on the front of the tree, as set on the Configuration page.</summary>
        public Task<IActionResult> ScrollingText(string? text) => PlayAndReturn(nameof(ScrollingText), text);

        /// <summary>Shows pictures on the front of the tree, as set on the Configuration page.</summary>
        public Task<IActionResult> Pictures() => PlayAndReturn(nameof(Pictures));

        /// <summary>The page that plays music (or listens to it) and sends what it hears to the music-reactive animation.</summary>
        public IActionResult Music()
        {
            return View();
        }
        public async Task<IActionResult> MusicReactive()
        {
            await _nowPlaying.Play(nameof(MusicReactive), "Music", _treePatterns.MusicReactive);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page that uses the phone's accelerometer to tilt a colour-splitting plane through the tree.</summary>
        public IActionResult TiltPlane()
        {
            return View();
        }

        /// <summary>Starts the Tilt Plane animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartTiltPlane()
        {
            await _nowPlaying.Play(nameof(TiltPlane), "Tilt Plane", _treePatterns.TiltPlane);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page that uses the phone's 3D tracking and accelerometer as a lightsaber slicing through the tree.</summary>
        public IActionResult Lightsaber()
        {
            return View();
        }

        /// <summary>Starts the Lightsaber animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartLightsaber()
        {
            await _nowPlaying.Play(nameof(Lightsaber), "Lightsaber", _treePatterns.Lightsaber);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Spray Paint, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult SprayPaint()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(SprayPaint)));
        }

        /// <summary>Starts the Spray Paint animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartSprayPaint()
        {
            await _nowPlaying.Play(nameof(SprayPaint), "Spray Paint", _treePatterns.SprayPaint);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Magic Wand, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult MagicWand()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(MagicWand)));
        }

        /// <summary>Starts the Magic Wand animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartMagicWand()
        {
            await _nowPlaying.Play(nameof(MagicWand), "Magic Wand", _treePatterns.MagicWand);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Firefighter, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult Firefighter()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(Firefighter)));
        }

        /// <summary>Starts the Firefighter animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartFirefighter()
        {
            await _nowPlaying.Play(nameof(Firefighter), "Firefighter", _treePatterns.Firefighter);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Rocket Launcher, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult RocketLauncher()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(RocketLauncher)));
        }

        /// <summary>Starts the Rocket Launcher animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartRocketLauncher()
        {
            await _nowPlaying.Play(nameof(RocketLauncher), "Rocket Launcher", _treePatterns.RocketLauncher);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Lightning Strike, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult LightningStrike()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(LightningStrike)));
        }

        /// <summary>Starts the Lightning Strike animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartLightningStrike()
        {
            await _nowPlaying.Play(nameof(LightningStrike), "Lightning Strike", _treePatterns.LightningStrike);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Target Practice, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult TargetPractice()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(TargetPractice)));
        }

        /// <summary>Starts the Target Practice animation on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartTargetPractice()
        {
            await _nowPlaying.Play(nameof(TargetPractice), "Target Practice", _treePatterns.TargetPractice);
            return StatusCode(StatusCodes.Status200OK);
        }

        /// <summary>The page for Brick Breaker, controlled by the phone's motion and its on-screen button.</summary>
        public IActionResult BrickBreaker()
        {
            return View("PhoneEffect", PhoneEffectPageModel.For(nameof(BrickBreaker)));
        }

        /// <summary>Starts the Brick Breaker game on the tree (controlled by the phone sending readings over SignalR).</summary>
        public async Task<IActionResult> StartBrickBreaker()
        {
            await _nowPlaying.Play(nameof(BrickBreaker), "Brick Breaker", _treePatterns.BrickBreaker);
            return StatusCode(StatusCodes.Status200OK);
        }

        public IActionResult LEDCoordinates()
        {
            if(!System.IO.File.Exists(Path.Combine(_webHostEnvironment.WebRootPath, "Config", "coordinates.csv")))
            {
                return NotFound("Coordinates file not found");
            }

            var coords = System.IO.File.ReadAllText(Path.Combine(_webHostEnvironment.WebRootPath, "Config", "coordinates.csv"));

            var json = Utilities.ConvertCsvFileToJsonObject(coords.Trim());

            return new ContentResult() { Content = json, ContentType = "application/json", StatusCode = StatusCodes.Status200OK };
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
