using System.Text.Json.Serialization;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// The test patterns the Fix a Failed LED page puts on the tree. They go by LED number (along the string), not by
    /// position, so they work whatever the coordinates file says (or if there isn't one).
    /// <list type="bullet">
    /// <item><see cref="LedRepairMode.WholeString"/>: every LED the same colour, changing together (red, green, blue) every
    /// couple of seconds. A working LED keeps in step; a failed one, and every one after it, flickers or stays dark.</item>
    /// <item><see cref="LedRepairMode.Marker"/>: LEDs before <see cref="Index"/> steady green, LED <see cref="Index"/> blinking
    /// white (once a second), and the rest steady red. If the blinking LED can be seen, it's working (and so are all
    /// before it). The first one after the last working LED doesn't go steady red.</item>
    /// </list>
    /// The page changes <see cref="Mode"/> and <see cref="Index"/> while the pattern's running, and it follows straight away.
    /// </summary>
    public sealed class LedRepairPattern
    {
        public const string Name = "LedRepair";
        public const string Label = "Fix a failed LED";

        private static readonly RGBValue Before = new(0, 140, 0);
        private static readonly RGBValue After = new(140, 0, 0);
        private static readonly RGBValue MarkerOn = new(255, 255, 255);
        private static readonly RGBValue[] WholeStringColours = [new(150, 0, 0), new(0, 150, 0), new(0, 0, 150)];

        private volatile LedRepairMode _mode = LedRepairMode.WholeString;
        private volatile int _index;

        public LedRepairMode Mode { get => _mode; set => _mode = value; }

        /// <summary>The LED (counting from 0 along the string) that blinks white in <see cref="LedRepairMode.Marker"/> mode.</summary>
        public int Index { get => _index; set => _index = value; }

        public async ValueTask Run(WledTreeClient client, CancellationToken cancellationToken)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!cancellationToken.IsCancellationRequested)
            {
                var start = client.LedIndexStart;
                var count = client.LedIndexEnd - start;
                var seconds = clock.Elapsed.TotalSeconds;
                if (_mode == LedRepairMode.WholeString)
                {
                    var colour = WholeStringColours[(int)(seconds / 2) % WholeStringColours.Length];
                    for (var i = 0; i < count; i++) client.SetLedColour(start + i, colour);
                }
                else
                {
                    var index = _index;
                    var markerLit = seconds % 1 < 0.5;
                    for (var i = 0; i < count; i++)
                    {
                        client.SetLedColour(start + i, i < index ? Before : i > index ? After : markerLit ? MarkerOn : Colours.Black);
                    }
                }
                await client.ApplyUpdate(cancellationToken, delayBeforeMS: 50);
            }
        }
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum LedRepairMode
    {
        WholeString,
        Marker,
    }
}
