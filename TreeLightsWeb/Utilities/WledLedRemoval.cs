using System.Text.Json.Nodes;

namespace TreeLightsWeb
{
    /// <summary>
    /// The changes to WLED's settings when LEDs are cut out of the string: its LED output(s) get shorter (in its config's
    /// hw.led), and the segments saved in its presets have their start and stop moved to match, so a preset that covered
    /// every LED still does, one that started after the cut still starts at the same LED, and so on.
    /// </summary>
    public static class WledLedRemoval
    {
        /// <summary>
        /// Where an LED range boundary (a start or stop) ends up when LEDs <paramref name="first"/> to
        /// <paramref name="first"/> + <paramref name="count"/> - 1 are taken out: moved down by however many of them were
        /// before it.
        /// </summary>
        public static int Shift(int bound, int first, int count) => bound - Math.Clamp(bound - first, 0, count);

        /// <summary>The LED outputs in WLED's config, before and after.</summary>
        public sealed record ConfigChange(int OldLedCount, int NewLedCount, JsonObject Patch);

        /// <summary>
        /// What to send to WLED's /json/cfg to shorten its LED outputs: its whole hw.led section (as it is, apart from
        /// each output's start and length, and the total), since WLED rebuilds every output from what it's sent.
        /// </summary>
        public static ConfigChange AdjustConfig(string configJson, int first, int count)
        {
            var config = JsonNode.Parse(configJson) as JsonObject ?? throw new InvalidOperationException("WLED's config isn't a JSON object.");
            if (config["hw"]?["led"] is not JsonObject led || led["ins"] is not JsonArray outputs || outputs.Count == 0)
            {
                throw new InvalidOperationException("Couldn't find WLED's LED outputs in its config (hw.led.ins).");
            }

            var oldTotal = 0;
            var newTotal = 0;
            foreach (var output in outputs.OfType<JsonObject>())
            {
                var start = output["start"]?.GetValue<int>() ?? 0;
                var length = output["len"]?.GetValue<int>() ?? throw new InvalidOperationException("One of WLED's LED outputs has no length.");
                var newStart = Shift(start, first, count);
                var newLength = Shift(start + length, first, count) - newStart;
                if (newLength <= 0)
                {
                    throw new InvalidOperationException($"Taking out those LEDs would leave WLED's LED output starting at LED {start} with no LEDs.");
                }
                output["start"] = newStart;
                output["len"] = newLength;
                oldTotal = Math.Max(oldTotal, start + length);
                newTotal = Math.Max(newTotal, newStart + newLength);
            }
            if (first + count > oldTotal)
            {
                throw new InvalidOperationException($"WLED only has {oldTotal} LEDs, so it can't have LED {first + count - 1} taken out.");
            }
            if (led.ContainsKey("total")) led["total"] = newTotal;

            var patch = new JsonObject { ["hw"] = new JsonObject { ["led"] = led.DeepClone() } };
            return new ConfigChange(oldTotal, newTotal, patch);
        }

        /// <summary>The presets with their segments moved to match (and the names of those that changed).</summary>
        public sealed record PresetsChange(string Json, List<string> Changed);

        /// <summary>
        /// WLED's presets.json with every saved segment's start and stop (and length, if it's there) moved to match the LEDs
        /// taken out. Presets that don't save segment bounds, playlists and API-command presets are left alone.
        /// </summary>
        public static PresetsChange AdjustPresets(string presetsJson, int first, int count)
        {
            var presets = JsonNode.Parse(presetsJson) as JsonObject ?? throw new InvalidOperationException("WLED's presets aren't a JSON object.");
            var changed = new List<string>();
            foreach (var (id, node) in presets)
            {
                if (node is not JsonObject preset) continue;
                var segments = preset["seg"] switch
                {
                    JsonArray array => array.OfType<JsonObject>().ToList(),
                    JsonObject single => [single],
                    _ => [],
                };
                var any = false;
                foreach (var segment in segments)
                {
                    if (!TryInt(segment["start"], out var start) || !TryInt(segment["stop"], out var stop)) continue;
                    var newStart = Shift(start, first, count);
                    var newStop = Shift(stop, first, count);
                    if (newStart == start && newStop == stop) continue;
                    segment["start"] = newStart;
                    segment["stop"] = newStop;
                    if (segment.ContainsKey("len")) segment["len"] = newStop - newStart;
                    any = true;
                }
                if (any)
                {
                    var name = preset["n"]?.GetValue<string>();
                    changed.Add(string.IsNullOrWhiteSpace(name) ? $"Preset {id}" : name);
                }
            }
            return new PresetsChange(presets.ToJsonString(), changed);
        }

        private static bool TryInt(JsonNode? node, out int value)
        {
            value = 0;
            return node is JsonValue v && v.TryGetValue(out value);
        }
    }
}
