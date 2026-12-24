using System.Diagnostics;

namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    /// <summary>
    /// Where the Song Light Show page's video is: the page sends its song and position a few times a second (and straight
    /// away when it's played, paused, moved or ends), and the light show works out the position in between.
    /// </summary>
    public sealed class SongClock
    {
        private readonly object _lock = new();
        private string? _songId;
        private double _position;
        private bool _playing, _ended;
        private long _updated = long.MinValue / 2;

        public void Update(string songId, double position, bool playing, bool ended)
        {
            lock (_lock)
            {
                (_songId, _position, _playing, _ended, _updated) = (songId, Math.Max(0, position), playing && !ended, ended, Stopwatch.GetTimestamp());
            }
        }

        public SongPosition Read()
        {
            lock (_lock)
            {
                var since = Stopwatch.GetElapsedTime(_updated).TotalSeconds;
                return new SongPosition(_songId, _position + (_playing ? since : 0), _playing, _ended, since);
            }
        }
    }

    /// <summary>
    /// The page's song and how far into its video it is (now, worked out from the last time the page said), whether it's
    /// playing or has ended, and how long since the page last said.
    /// </summary>
    public readonly record struct SongPosition(string? SongId, double Seconds, bool Playing, bool Ended, double SecondsSinceUpdate)
    {
        /// <summary>Whether the page is still sending (it sends every half second or so while it's open).</summary>
        public bool IsLive => SecondsSinceUpdate < 4;
    }
}
