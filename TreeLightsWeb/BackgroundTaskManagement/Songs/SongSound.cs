using System.Text.Json;

namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    /// <summary>
    /// How a song sounds all the way through, worked out from its audio (by tools/SongAnalysis/sound_curves.py), so the
    /// lights can follow how loud it is, who's singing and how high, as well as the beat.
    /// </summary>
    public sealed class SongSound
    {
        private const int DefaultRate = 20;

        // How many values a second there are in each curve, and the curves (0-255; base64 in the file)
        public int Rate { get; set; } = DefaultRate;
        public byte[] Volume { get; set; } = [];
        public byte[] Voice { get; set; } = [];
        public byte[] Pitch { get; set; } = [];
        public byte[] Hits { get; set; } = [];
        public byte[] Bright { get; set; } = [];

        /// <summary>The song's sound at a time (seconds into the audio).</summary>
        public SoundLevels At(double time) =>
            new(Read(Volume, time), Read(Voice, time), Read(Pitch, time), Read(Hits, time), Read(Bright, time));

        private float Read(byte[] curve, double time)
        {
            var at = time * Rate;
            if (curve.Length == 0 || at < 0 || at >= curve.Length) return 0;
            var i = (int)at;
            var next = curve[Math.Min(i + 1, curve.Length - 1)];
            return (float)(curve[i] + (next - curve[i]) * (at - i)) / 255;
        }

        public static SongSound? Load(string file, JsonSerializerOptions options)
        {
            var sound = JsonSerializer.Deserialize<SongSound>(File.ReadAllText(file), options);
            return sound is { Rate: > 0, Volume.Length: > 0 } ? sound : null;
        }
    }

    /// <summary>How a song sounds at one moment, each from 0 to 1.</summary>
    /// <param name="Volume">How loud it is, from the song's quietest to its loudest.</param>
    /// <param name="Voice">How strongly someone's singing.</param>
    /// <param name="Pitch">How high they're singing, from the song's lowest notes to its highest.</param>
    /// <param name="Hit">The attack of a note, drum or chord (dying away after it), whether or not it's on the beat.</param>
    /// <param name="Bright">How much high, bright sound there is (cymbals, strings, bells).</param>
    public readonly record struct SoundLevels(float Volume, float Voice, float Pitch, float Hit, float Bright);
}
