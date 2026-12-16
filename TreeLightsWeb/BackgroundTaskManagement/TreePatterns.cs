using System.Diagnostics;
using System.Numerics;
using Microsoft.AspNetCore.SignalR;
using TreeLightsWeb.BackgroundTaskManagement.Effects;
using TreeLightsWeb.Settings;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    public partial class TreePatterns
    {
        // The browser preview (the Tree page) is sent the LEDs' colours at most this often, so a fast animation can't flood it
        private const int PreviewIntervalMS = 50;
        // Animations made from an effect aim for 40 frames a second (WLED and the LEDs set the real limit)
        private const int EffectFrameIntervalMS = 25;

        private readonly IHubContext<TreeHub> _contextHub;
        private readonly MusicLevels _musicLevels;
        private readonly TreeSettingsService _settings;
        private readonly IWebHostEnvironment _environment;
        private readonly NowPlaying _nowPlaying;
        private readonly Dictionary<int, RGBValue> _previewChanges = [];
        private long _lastPreview = long.MinValue / 2;
        private ShowcaseEffect? _showcaseEffect;
        private readonly List<string> _showcaseOrder = new();

        public TreePatterns(IHubContext<TreeHub> contextHub, MusicLevels musicLevels, TreeSettingsService settings, IWebHostEnvironment environment,
                            NowPlaying nowPlaying)
        {
            _contextHub = contextHub;
            _musicLevels = musicLevels;
            _settings = settings;
            _environment = environment;
            _nowPlaying = nowPlaying;
        }
        private async Task DelayNoException(int delay, CancellationToken ct)
        {
            try
            {
                await Task.Delay(delay, ct);
            }
            catch (TaskCanceledException) { }
        }
        private async Task ApplyUpdate(WledTreeClient client, CancellationToken ct, int delayBeforeMS = 0, int delayAfterMS = 0)
        {
            var ledUpdates = await client.ApplyUpdate(ct, delayBeforeMS, delayAfterMS);

            foreach (var ledUpdate in ledUpdates)
            {
                _previewChanges[ledUpdate.LedIndex] = ledUpdate.NewColour;
            }
            var now = Environment.TickCount64;
            if (_previewChanges.Count != 0 && now - _lastPreview >= PreviewIntervalMS)
            {
                _lastPreview = now;
                var changes = _previewChanges.Select(c => new WledClient.LedUpdate(c.Key, c.Value)).ToArray();
                _previewChanges.Clear();
                await _contextHub.Clients.All.SendAsync("UpdateLeds", changes);
            }
        }

        private static int ScaleDelay(int milliseconds, float speed) =>
            Math.Max(1, (int)MathF.Round(milliseconds / Math.Max(0.01f, speed)));

        /// <summary>Skips to the next animation in the Showcase, if the Showcase is running.</summary>
        public void RequestShowcaseSkip() => _showcaseEffect?.RequestSkip();

        /// <summary>
        /// Pauses the showcase timer while keeping the current animation playing.
        /// Useful for manual navigation: pause, then use next/previous, then unpause.
        /// </summary>
        public void PauseShowcase() => _showcaseEffect?.Pause();

        /// <summary>
        /// Resumes the showcase timer, re-introducing the countdown for the current effect.
        /// </summary>
        public void ResumeShowcase() => _showcaseEffect?.Resume();

        /// <summary>Requests moving to the next effect in the Showcase order.</summary>
        public void RequestShowcaseNext() => _showcaseEffect?.RequestNext();

        /// <summary>Requests moving to the previous effect (reverse order to next).</summary>
        public void RequestShowcasePrevious() => _showcaseEffect?.RequestPrevious();

        /// <summary>
        /// Get the previous effect name in the recorded order. Returns null if we have no previous.
        /// </summary>
        internal string? GetPreviousEffectName()
        {
            if (_showcaseOrder.Count < 2) return null;
            var idx = _showcaseOrder.Count - 2;
            return _showcaseOrder[idx];
        }

        /// <summary>Get the current pause state of the showcase.</summary>
        internal bool GetShowcasePaused() => _showcaseEffect?.IsPaused ?? false;

        /// <summary>
        /// Start the showcase paused, anchored to a given effect (or the first effect if none given).
        /// If the current playing animation is in the showcase list, next means the one after it
        /// in the config order; previous means the one before it.
        /// If nothing is playing or it's not in the list, start at the first effect in config order.
        /// </summary>
        public void StartShowcaseFromEffect(string? currentlyPlayingName, bool forward)
        {
            var effects = ShowcaseLineUp();
            if (effects.Count == 0) return;

            // Determine the starting index in the showcase config order.
            int startIndex;
            if (!string.IsNullOrEmpty(currentlyPlayingName) && effects.Contains(currentlyPlayingName))
            {
                // The current animation is in the showcase list.
                var currentIdx = effects.IndexOf(currentlyPlayingName);
                if (forward)
                {
                    // Next: go to the one after it in the config order.
                    startIndex = (currentIdx + 1) % effects.Count;
                }
                else
                {
                    // Previous: go to the one before it (wrap to last).
                    startIndex = (currentIdx - 1 + effects.Count) % effects.Count;
                }
            }
            else
            {
                // Nothing playing, or not in showcase list: start at the first effect.
                startIndex = 0;
            }

            var startName = effects[startIndex];

            // Create a custom effect list that puts startName first.
            var orderedEffects = new List<string> { startName };
            // Add the rest in the normal order, skipping startName.
            foreach (var name in effects)
            {
                if (name != startName) orderedEffects.Add(name);
            }

            var secondsEach = () => _settings.ShowcaseSecondsEach;
            var speedOf = _settings.SpeedFor;
            var showing = (name, next, seconds) =>
            {
                Console.WriteLine($"Showcase: {ShowcaseLabel(name)}");
                _nowPlaying.ShowcaseShowing(name, ShowcaseLabel(name), seconds, next, ShowcaseLabel(next), paused: true);
            };

            var tree = TreeGeometry.For(_treeClient);
            var effectsFunc = () => (IReadOnlyList<string>)orderedEffects;
            var create = name => CreateEffect(name, tree);
            var effect = new ShowcaseEffect(tree, effectsFunc, create, secondsEach, speedOf, showing);
            effect.Pause();
            _showcaseEffect = effect;
            _showcaseOrder.Add(startName);
        }

        /// <summary>Run an effect until the animation's stopped: draws a frame from the time since it started, sends it, and repeats
        /// (about every 25ms, or as fast as the tree can be updated if that's slower; either way it runs at the same speed).
        /// When <paramref name="speedAnimation"/> is given, its configured speed multiplier scales how fast time passes for it
        /// (accumulated from frame deltas, so changing the speed while it's running is smooth).
        /// </summary>
        private async ValueTask RunEffect(WledTreeClient client, CancellationToken cancellationToken, Func<TreeGeometry, ITreeEffect> createEffect,
                                          string? speedAnimation = null)
        {
            var tree = TreeGeometry.For(client);
            var effect = createEffect(tree);
            var se = effect as ShowcaseEffect;
            if (se != null) _showcaseEffect = se;
            try
            {
                var frame = new ColourBuffer(tree.Count);
                var ledCount = Math.Min(tree.Count, client.LedIndexEnd - client.LedIndexStart);
                var clock = Stopwatch.StartNew();
                var previous = 0.0;
                var effectTime = 0.0;
                while (!cancellationToken.IsCancellationRequested)
                {
                    var now = clock.Elapsed.TotalSeconds;
                    var realDt = (float)Math.Clamp(now - previous, 0, 0.1);
                    previous = now;

                    var dt = speedAnimation == null ? realDt : realDt * _settings.SpeedFor(speedAnimation);
                    effectTime += dt;

                    effect.Render((float)effectTime, dt, frame);
                    for (var i = 0; i < ledCount; i++)
                    {
                        client.SetLedColour(i, frame.ToRGBValue(i));
                    }
                    await ApplyUpdate(client, cancellationToken, delayAfterMS: EffectFrameIntervalMS);
                }
            }
            finally
            {
                if (_showcaseEffect == se) _showcaseEffect = null;
                (effect as IDisposable)?.Dispose();
            }
        }

        private interface IClassicCanvas
        {
            IReadOnlyList<Vector3> LedCoordinates { get; }
            int LedIndexStart { get; }
            int LedIndexEnd { get; }
            void SetLedColour(int ledIndex, RGBValue colour);
            void SetAllLeds(RGBValue colour);
            void SetLedsColours(WledClient.LedUpdate[] updates);
            void SetLedsColours(Func<Vector3, RGBValue> func);
            Task ApplyUpdate(CancellationToken ct, int delayBeforeMS = 0, int delayAfterMS = 0);
        }

        private sealed class WledCanvas(TreePatterns patterns, WledTreeClient client) : IClassicCanvas
        {
            public IReadOnlyList<Vector3> LedCoordinates => client.LedCoordinates;
            public int LedIndexStart => client.LedIndexStart;
            public int LedIndexEnd => client.LedIndexEnd;
            public void SetLedColour(int ledIndex, RGBValue colour) => client.SetLedColour(ledIndex, colour);
            public void SetAllLeds(RGBValue colour) => client.SetAllLeds(colour);
            public void SetLedsColours(WledClient.LedUpdate[] updates) => client.SetLedsColours(updates);
            public void SetLedsColours(Func<Vector3, RGBValue> func) => client.SetLedsColours(func);
            public Task ApplyUpdate(CancellationToken ct, int delayBeforeMS = 0, int delayAfterMS = 0) =>
                patterns.ApplyUpdate(client, ct, delayBeforeMS, delayAfterMS);
        }

        private sealed class BufferCanvas(IReadOnlyList<Vector3> coordinates) : IClassicCanvas
        {
            private readonly RGBValue[] _staging = new RGBValue[coordinates.Count];
            private readonly RGBValue[] _committed = new RGBValue[coordinates.Count];
            private readonly object _lock = new();
            private long _lastUpdate;
            private long _minTicksForNextUpdate;

            public IReadOnlyList<Vector3> LedCoordinates => coordinates;
            public int LedIndexStart => 0;
            public int LedIndexEnd => coordinates.Count;

            public void SetLedColour(int ledIndex, RGBValue colour) => _staging[ledIndex] = colour;

            public void SetAllLeds(RGBValue colour) => Array.Fill(_staging, colour);

            public void SetLedsColours(WledClient.LedUpdate[] updates)
            {
                foreach (var update in updates) _staging[update.LedIndex] = update.NewColour;
            }

            public void SetLedsColours(Func<Vector3, RGBValue> func)
            {
                for (var i = 0; i < coordinates.Count; i++) _staging[i] = func(coordinates[i]);
            }

            public async Task ApplyUpdate(CancellationToken ct, int delayBeforeMS = 0, int delayAfterMS = 0)
            {
                var now = Environment.TickCount64;
                var waitUntil = Math.Max(_lastUpdate + delayBeforeMS, _minTicksForNextUpdate);
                if (now < waitUntil)
                {
                    try
                    {
                        await Task.Delay((int)(waitUntil - now), ct);
                    }
                    catch (TaskCanceledException) { }
                    now = Environment.TickCount64;
                }
                if (ct.IsCancellationRequested) return;
                lock (_lock) Array.Copy(_staging, _committed, _staging.Length);
                _lastUpdate = now;
                _minTicksForNextUpdate = now + delayAfterMS;
            }

            public void CopyTo(ColourBuffer frame)
            {
                lock (_lock)
                {
                    for (var i = 0; i < _committed.Length; i++)
                    {
                        var c = _committed[i];
                        frame.Set(i, c.Red / 255f, c.Green / 255f, c.Blue / 255f);
                    }
                }
            }
        }

        private class ShowcaseClassicEffect : ITreeEffect, IDisposable
        {
            private readonly BufferCanvas _canvas;
            private readonly CancellationTokenSource _cts = new();
            private readonly Task _runner;

            public ShowcaseClassicEffect(TreeGeometry tree, Func<IClassicCanvas, CancellationToken, ValueTask> run)
            {
                _canvas = new BufferCanvas(tree.Coordinates);
                _runner = Task.Run(async () =>
                {
                    try
                    {
                        await run(_canvas, _cts.Token);
                    }
                    catch (OperationCanceledException) { }
                });
            }

            public bool IsFinished => _runner.IsCompleted;

            public void Render(float t, float dt, ColourBuffer frame) => _canvas.CopyTo(frame);

            public void Dispose()
            {
                _cts.Cancel();
                _runner.ContinueWith(_ => _cts.Dispose(), TaskScheduler.Default);
            }
        }

        private sealed class ShowcaseCompletableClassicEffect(
            TreeGeometry tree, Func<IClassicCanvas, CancellationToken, ValueTask> run)
            : ShowcaseClassicEffect(tree, run), ICompletableEffect;

        private static ITreeEffect ClassicEffect(TreeGeometry tree, Func<IClassicCanvas, CancellationToken, ValueTask> run,
                                                 bool waitForCompletion = false) =>
            waitForCompletion ? new ShowcaseCompletableClassicEffect(tree, run) : new ShowcaseClassicEffect(tree, run);
    }
}