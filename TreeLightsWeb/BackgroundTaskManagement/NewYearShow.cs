using TreeLightsWeb.Settings;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// Starts the New Year countdown by itself on New Year's Eve (if it's switched on, at the start time on the
    /// Configuration page; if the app starts later than that, it starts straight away and joins in at the right point),
    /// and rehearsals of it with a pretend midnight. When the fireworks finish, whatever was playing before goes back on.
    /// Stopping it (e.g. from the home page) stops it for that New Year: it isn't started again unless the app restarts.
    /// </summary>
    public sealed class NewYearShow(TreeSettingsService settings, NowPlaying nowPlaying, IServiceProvider services, ILogger<NewYearShow> logger)
        : BackgroundService
    {
        public const string AnimationName = "NewYear";
        /// <summary>How long a rehearsal's fireworks go on for.</summary>
        public const double RehearsalFireworksSeconds = 60;

        private int _startedForYear;
        // What was playing before the countdown started (kept across rehearsals and the real thing)
        private string? _before;

        /// <summary>When the countdown runs, from the current settings.</summary>
        public NewYearSchedule Schedule => NewYearSchedule.For(settings.Current, DateTimeOffset.UtcNow);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            do
            {
                try
                {
                    var now = DateTimeOffset.UtcNow;
                    var schedule = Schedule;
                    if (schedule.Enabled && schedule.IsDue(now) && _startedForYear != schedule.Year)
                    {
                        _startedForYear = schedule.Year;
                        logger.LogInformation("Starting the New Year countdown for {Year} (midnight is {Midnight:u}, {Seconds:0.0}s away)",
                                              schedule.Year, schedule.MidnightUtc, (schedule.MidnightUtc - now).TotalSeconds);
                        await Start(() => (schedule.MidnightUtc - DateTimeOffset.UtcNow).TotalSeconds,
                                    (schedule.EndUtc - schedule.MidnightUtc).TotalSeconds, "New Year countdown");
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Couldn't start the New Year countdown");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        /// <summary>
        /// Plays the countdown with a pretend midnight <paramref name="secondsToMidnight"/> from now, and a minute of
        /// fireworks, then goes back to what was playing.
        /// </summary>
        public Task<NowPlayingState> Rehearse(double secondsToMidnight)
        {
            var midnight = DateTimeOffset.UtcNow.AddSeconds(secondsToMidnight);
            return Start(() => (midnight - DateTimeOffset.UtcNow).TotalSeconds, RehearsalFireworksSeconds, "New Year countdown (rehearsal)");
        }

        private Task<NowPlayingState> Start(Func<double> secondsToMidnight, double fireworksSeconds, string label)
        {
            var playing = nowPlaying.State.Name;
            if (playing != AnimationName) _before = playing;
            var patterns = services.GetRequiredService<TreePatterns>();
            return nowPlaying.Play(AnimationName, label, async (client, cancellationToken) =>
            {
                if (await patterns.NewYear(client, cancellationToken, secondsToMidnight, fireworksSeconds))
                {
                    // (Not awaited: it stops this animation, which is finishing anyway, to start the next)
                    _ = Task.Run(PlayWhatWasPlaying);
                }
            });
        }

        private async Task PlayWhatWasPlaying()
        {
            try
            {
                var before = _before;
                _before = null;
                var animation = TreePatterns.FindAnimation(before);
                var patterns = services.GetRequiredService<TreePatterns>();
                var play = animation == null ? null : patterns.AnimationNamed(animation.Name);
                if (animation != null && play != null && nowPlaying.State.Name is null or AnimationName)
                {
                    logger.LogInformation("New Year countdown finished; going back to {Animation}", animation.Label);
                    await nowPlaying.Play(animation.Name, animation.Label, play);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Couldn't go back to what was playing after the New Year countdown");
            }
        }
    }
}
