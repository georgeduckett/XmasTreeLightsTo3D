namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// The score of a game played with the phone (Target Practice, Brick Breaker), for the phone's page to show: the effect on
    /// the tree updates it, and the page asks for it a few times a second through <see cref="TreeHub"/>. Each game keeps its
    /// own best score.
    /// </summary>
    public sealed class PhoneGameStatus
    {
        private readonly object _lock = new();
        private PhoneGameSnapshot _current = new("idle", 0, 0, 0, 0, 0, 0, "");
        private readonly Dictionary<string, int> _best = [];

        /// <param name="lives">For a game played with lives rather than against the clock: how many are left (otherwise null).</param>
        /// <param name="level">For a game with levels: the one being played.</param>
        /// <param name="progress">For a game with levels: how far through this one (0 to 1).</param>
        /// <param name="game">Which game it is, so each keeps its own best score.</param>
        public void Update(string state, int score, double secondsLeft, int hits, int misses, int combo, string message,
                           int? lives = null, int? level = null, double? progress = null, string game = "")
        {
            lock (_lock)
            {
                var best = Math.Max(score, _best.GetValueOrDefault(game));
                _best[game] = best;
                _current = new PhoneGameSnapshot(state, score, best, Math.Max(0, secondsLeft), hits, misses, combo, message,
                                                 lives, level, progress);
            }
        }

        public PhoneGameSnapshot Read()
        {
            lock (_lock) return _current;
        }
    }

    /// <param name="State">"countdown", "ready", "playing" or "over" (or "idle" before a game's started).</param>
    /// <param name="Message">The latest thing to tell the player, such as "Hit! +3".</param>
    /// <param name="Lives">Lives left, for a game played with lives (null for one played against the clock).</param>
    /// <param name="Level">The level being played, for a game with levels.</param>
    /// <param name="Progress">How far through the level (0 to 1), for a game with levels.</param>
    public sealed record PhoneGameSnapshot(string State, int Score, int Best, double SecondsLeft, int Hits, int Misses, int Combo,
                                           string Message, int? Lives = null, int? Level = null, double? Progress = null);
}
