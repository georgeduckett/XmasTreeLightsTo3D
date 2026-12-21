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
        public sealed record RemoveRequest(int First, int Count, bool UpdateWled = false);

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
                backups = CoordinatesFileEditor.Backups(CoordinatesPath).Select(b => new
                {
                    b.FileName, b.SavedAt, b.FirstRemoved, b.CountRemoved,
                    wledChanged = System.IO.File.Exists(WledBackupPaths(b.FileName).Config),
                }),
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
        /// What updating WLED would change if LEDs <paramref name="first"/> to <paramref name="first"/> +
        /// <paramref name="count"/> - 1 were taken out: its LED count, before and after, and the presets whose segments
        /// would move. Also says if WLED's LED count doesn't match the coordinates file (so it may have been changed already).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> WledPreview(int first, int count)
        {
            if (!treeClient.IsConnected)
            {
                return Json(new { available = false, problem = "The tree isn't connected." });
            }
            try
            {
                var plan = await PlanWledChange(first, count);
                return Json(new { available = true, plan.Config.OldLedCount, plan.Config.NewLedCount, presets = plan.Presets.Changed, problem = plan.Problem });
            }
            catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                return Json(new { available = false, problem = ex.Message });
            }
        }

        private sealed record WledPlan(string ConfigJson, string PresetsJson, WledLedRemoval.ConfigChange Config, WledLedRemoval.PresetsChange Presets, string? Problem);

        private async Task<WledPlan> PlanWledChange(int first, int count)
        {
            var configJson = await treeClient.GetJsonConfigAsync();
            var presetsJson = await treeClient.GetPresetsJsonAsync();
            var config = WledLedRemoval.AdjustConfig(configJson, first, count);
            var presets = WledLedRemoval.AdjustPresets(presetsJson, first, count);
            var fileCount = System.IO.File.Exists(CoordinatesPath) ? CoordinatesFileEditor.CountLeds(System.IO.File.ReadAllText(CoordinatesPath)) : (int?)null;
            var problem = fileCount != null && fileCount != config.OldLedCount
                ? $"WLED has {config.OldLedCount} LEDs but the coordinates file has {fileCount}, so WLED may have been changed already."
                : null;
            return new WledPlan(configJson, presetsJson, config, presets, problem);
        }

        /// <summary>
        /// Takes LEDs out of the coordinates file (after they've been cut out of the string), numbering those after them
        /// down, and uses the new coordinates straight away. A copy of the file is saved first, so it can be undone.
        /// With <see cref="RemoveRequest.UpdateWled"/>, WLED's LED count is reduced to match and its presets' segments are
        /// moved, then it's restarted (copies of its config and presets are saved too, and undone with the file).
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Remove([FromBody] RemoveRequest request)
        {
            if (request.Count < 1 || request.Count > MaxRemovedAtOnce)
            {
                return BadRequest($"Remove between 1 and {MaxRemovedAtOnce} LEDs at a time.");
            }

            // Work out WLED's changes first, so nothing's changed if they can't be made
            WledPlan? plan = null;
            if (request.UpdateWled)
            {
                if (!treeClient.IsConnected) return BadRequest("The tree isn't connected, so WLED can't be updated. Untick updating WLED to just update the file.");
                try
                {
                    plan = await PlanWledChange(request.First, request.Count);
                }
                catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
                {
                    return BadRequest($"Couldn't read WLED's settings, so nothing's been changed: {ex.Message}");
                }
                if (plan.Problem != null) return BadRequest(plan.Problem + " Nothing's been changed. Untick updating WLED to just update the file.");
            }

            string text;
            CoordinatesFileEditor.RemoveResult result;
            try
            {
                (text, result) = CoordinatesFileEditor.RemoveLedsFromFile(CoordinatesPath, request.First, request.Count);
            }
            catch (Exception ex) when (ex is ArgumentException or FileNotFoundException)
            {
                return BadRequest(ex.Message);
            }
            treeClient.SetCoordinates(text);
            logger.LogInformation("Removed {Count} LED(s) from {First} from the coordinates file (saved a copy as {Backup})", request.Count, request.First, result.Backup.FileName);

            object? wled = null;
            if (plan != null)
            {
                var (configBackup, presetsBackup) = WledBackupPaths(result.Backup.FileName);
                await System.IO.File.WriteAllTextAsync(configBackup, plan.ConfigJson);
                await System.IO.File.WriteAllTextAsync(presetsBackup, plan.PresetsJson);
                string? error = null;
                try
                {
                    await nowPlaying.Stop(); // (the LED count's about to change under it)
                    await treeClient.PostJsonConfigAsync(plan.Config.Patch.ToJsonString());
                    if (plan.Presets.Changed.Count > 0) await treeClient.UploadFileAsync("presets.json", plan.Presets.Json);
                    if (!await treeClient.RebootAndReloadAsync(TimeSpan.FromSeconds(45)))
                    {
                        error = "WLED was updated, but hasn't come back after restarting yet. Check it's running, then use Reconnect.";
                    }
                    logger.LogInformation("Updated WLED: {Old} LEDs to {New}, moved segments in presets {Presets}", plan.Config.OldLedCount, plan.Config.NewLedCount, string.Join(", ", plan.Presets.Changed));
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    logger.LogWarning(ex, "Couldn't update WLED");
                    error = $"The coordinates file was updated, but WLED couldn't be: {ex.Message}";
                }
                wled = new { plan.Config.OldLedCount, plan.Config.NewLedCount, presets = plan.Presets.Changed, error };
            }
            return Json(new { result.LedCount, result.Backup, wled, info = InfoObject() });
        }

        /// <summary>
        /// Puts back the coordinates file as it was before the last removal, and WLED's LED outputs and presets too if
        /// they were changed with it (restarting WLED).
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Undo()
        {
            var restored = CoordinatesFileEditor.UndoLastRemoval(CoordinatesPath);
            if (restored == null)
            {
                return BadRequest("There's no change to the coordinates file to undo.");
            }
            treeClient.SetCoordinates(restored.Value.Text);
            logger.LogInformation("Restored the coordinates file from {Backup}", restored.Value.Backup.FileName);

            object? wled = null;
            var (configBackup, presetsBackup) = WledBackupPaths(restored.Value.Backup.FileName);
            if (System.IO.File.Exists(configBackup) && System.IO.File.Exists(presetsBackup))
            {
                string? error = null;
                try
                {
                    if (!treeClient.IsConnected) throw new HttpRequestException("the tree isn't connected");
                    var savedLeds = System.Text.Json.Nodes.JsonNode.Parse(await System.IO.File.ReadAllTextAsync(configBackup))?["hw"]?["led"]
                                    ?? throw new InvalidOperationException("the saved copy of WLED's config has no LED outputs");
                    var patch = new System.Text.Json.Nodes.JsonObject { ["hw"] = new System.Text.Json.Nodes.JsonObject { ["led"] = savedLeds.DeepClone() } };
                    await nowPlaying.Stop();
                    await treeClient.PostJsonConfigAsync(patch.ToJsonString());
                    await treeClient.UploadFileAsync("presets.json", await System.IO.File.ReadAllTextAsync(presetsBackup));
                    if (!await treeClient.RebootAndReloadAsync(TimeSpan.FromSeconds(45)))
                    {
                        error = "WLED was put back, but hasn't come back after restarting yet. Check it's running, then use Reconnect.";
                    }
                    System.IO.File.Delete(configBackup);
                    System.IO.File.Delete(presetsBackup);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
                {
                    logger.LogWarning(ex, "Couldn't put WLED back");
                    error = $"The coordinates file was put back, but WLED couldn't be ({ex.Message}). Its saved settings are in Config/CoordinateBackups.";
                }
                wled = new { error };
            }
            return Json(new { ledCount = CoordinatesFileEditor.CountLeds(restored.Value.Text), restored.Value.Backup, wled, info = InfoObject() });
        }

        /// <summary>Where the copies of WLED's config and presets are saved, next to the coordinates file's copy.</summary>
        private (string Config, string Presets) WledBackupPaths(string backupFileName)
        {
            var folder = CoordinatesFileEditor.BackupFolder(CoordinatesPath);
            var stem = Path.GetFileNameWithoutExtension(backupFileName);
            return (Path.Combine(folder, stem + ".wled-cfg.json"), Path.Combine(folder, stem + ".wled-presets.json"));
        }
    }
}
