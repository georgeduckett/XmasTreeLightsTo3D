namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// The score of a game played with the phone (Target Practice), for the phone's page to show: the effect on the tree
    /// updates it, and the page asks for it a few times a second through <see cref="TreeHub"/>.
    /// </summary>
    public sealed class PhoneGameStatus
    {
        private readonly object _lock = new();
        private PhoneGameSnapshot _current = new("idle", 0, 0, 0, 0, 0, 0, "");
        private int _best;

        public void Update(string state, int score, double secondsLeft, int hits, int misses, int combo, string message)
        {
            lock (_lock)
            {
                if (score > _best) _best = score;
                _current = new PhoneGameSnapshot(state, score, _best, Math.Max(0, secondsLeft), hits, misses, combo, message);
            }
        }

        public PhoneGameSnapshot Read()
        {
            lock (_lock) return _current;
        }
    }

    /// <param name="State">"countdown", "playing" or "over" (or "idle" before a game's started).</param>
    /// <param name="Message">The latest thing to tell the player, such as "Hit! +3".</param>
    public sealed record PhoneGameSnapshot(string State, int Score, int Best, double SecondsLeft, int Hits, int Misses, int Combo, string Message);
}
