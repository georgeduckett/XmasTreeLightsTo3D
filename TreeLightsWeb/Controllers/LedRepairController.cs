using Microsoft.AspNetCore.Mvc;
using TreeLightsWeb.BackgroundTaskManagement;
using TreeLightsWeb.Settings;
using WLEDInterface;

namespace TreeLightsWeb.Controllers
{
    /// <summary>
    /// The Fix a Failed LED page: it finds the failed LED (with test patterns on the tree, see <see cref="LedRepairPattern"/>),
    /// guides the repair (cutting the LED out and joining the wires either side), and then takes the LED out of the
    /// coordinates file, numbering the LEDs after it down to match the string.
    /// </summary>
    public class LedRepairController(WledTreeClient treeClient, NowPlaying nowPlaying, LedRepairPattern pattern,
                                     TreeSettingsService settings, IWebHostEnvironment environment, ILogger<LedRepairController> logger)
        : Controller
    {
        public sealed record ShowRequest(LedRepairMode Mode, int Index);
        public sealed record RemoveRequest(int First, int Count);

        /// <summary>The most LEDs that can be taken out of the file in one go (more than a couple suggests a mistake).</summary>
        public const int MaxRemovedAtOnce = 5;

        private string CoordinatesPath => Path.Combine(environment.WebRootPath, "Config", "coordinates.csv");

        public IActionResult Index() => View();

        /// <summary>
        /// What the page needs: how many LEDs WLED drives, the LEDs' positions (to show where one is on the tree), which way
        /// the tree faces, and the copies of the coordinates file saved before LEDs were removed (newest first).
        /// </summary>
        [HttpGet]
        public IActionResult Info() => Json(InfoObject());

        private object InfoObject()
        {
            float[][]? coordinates = null;
            try
            {
                coordinates = treeClient.LedCoordinates.Select(c => new[] { c.X, c.Y, c.Z }).ToArray();
            }
            catch (InvalidOperationException) { } // no coordinates yet
            var wledUri = Environment.GetEnvironmentVariable("TreeURIBase");
            return new
            {
                connected = treeClient.IsConnected,
                wledLedCount = treeClient.IsConnected ? treeClient.LedIndexEnd - treeClient.LedIndexStart : (int?)null,
                wledLedSettings = string.IsNullOrWhiteSpace(wledUri) ? null : wledUri.TrimEnd('/') + "/settings/leds",
                coordinates,
                orientation = settings.Orientation,
                backups = CoordinatesFileEditor.Backups(CoordinatesPath),
                showing = nowPlaying.State.Name == LedRepairPattern.Name ? new { mode = pattern.Mode, index = pattern.Index } : null,
            };
        }

        /// <summary>Shows a test pattern on the tree (or changes the one that's showing).</summary>
        [HttpPost]
        public async Task<IActionResult> Show([FromBody] ShowRequest request)
        {
            if (!treeClient.IsConnected)
            {
                return BadRequest("The tree isn't connected, so the test pattern can't be shown.");
            }
            var count = treeClient.LedIndexEnd - treeClient.LedIndexStart;
            pattern.Mode = request.Mode;
            pattern.Index = Math.Clamp(request.Index, 0, Math.Max(0, count - 1));
            if (nowPlaying.State.Name != LedRepairPattern.Name)
            {
                await nowPlaying.Play(LedRepairPattern.Name, LedRepairPattern.Label, pattern.Run);
            }
            return Ok();
        }

        /// <summary>Takes the test pattern off the tree (stops whatever's playing).</summary>
        [HttpPost]
        public async Task<IActionResult> Stop()
        {
            await nowPlaying.Stop();
            return Ok();
        }

        /// <summary>
        /// Takes LEDs out of the coordinates file (after they've been cut out of the string), numbering those after them
        /// down, and uses the new coordinates straight away. A copy of the file is saved first, so it can be undone.
        /// </summary>
        [HttpPost]
        public IActionResult Remove([FromBody] RemoveRequest request)
        {
            if (request.Count < 1 || request.Count > MaxRemovedAtOnce)
            {
                return BadRequest($"Remove between 1 and {MaxRemovedAtOnce} LEDs at a time.");
            }
            try
            {
                var (text, result) = CoordinatesFileEditor.RemoveLedsFromFile(CoordinatesPath, request.First, request.Count);
                treeClient.SetCoordinates(text);
                logger.LogInformation("Removed {Count} LED(s) from {First} from the coordinates file (saved a copy as {Backup})", request.Count, request.First, result.Backup.FileName);
                return Json(new { result.LedCount, result.Backup, info = InfoObject() });
            }
            catch (Exception ex) when (ex is ArgumentException or FileNotFoundException)
            {
                return BadRequest(ex.Message);
            }
        }

        /// <summary>Puts back the coordinates file as it was before the last removal.</summary>
        [HttpPost]
        public IActionResult Undo()
        {
            var restored = CoordinatesFileEditor.UndoLastRemoval(CoordinatesPath);
            if (restored == null)
            {
                return BadRequest("There's no change to the coordinates file to undo.");
            }
            treeClient.SetCoordinates(restored.Value.Text);
            logger.LogInformation("Restored the coordinates file from {Backup}", restored.Value.Backup.FileName);
            return Json(new { ledCount = CoordinatesFileEditor.CountLeds(restored.Value.Text), restored.Value.Backup, info = InfoObject() });
        }
    }
}
