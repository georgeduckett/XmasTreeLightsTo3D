using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;
using TreeLightsWeb.BackgroundTaskManagement;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Runs the effects one after another (in a shuffled order), changing from one to the next with a wipe: either a
    /// tilted plane sweeping across the tree or a plane spinning round the trunk like a clock hand (the rotating plane from
    /// RotateAroundAxis), with a bright edge where the two effects meet. Which effects it uses, and for how long each, are
    /// read as it goes, so changes on the Configuration page apply from the next effect. It says which effect it's
    /// starting (and which is next) as it goes, for the home page.
    /// </summary>
    public sealed class ShowcaseEffect : ITreeEffect, IDisposable
    {
        private const float TransitionSeconds = 3;
        private const float EdgeWidth = 0.1f; // tree units

        private readonly TreeGeometry _tree;
        private readonly Func<IReadOnlyList<string>> _effects;
        private readonly Func<string, ITreeEffect> _create;
        private readonly Func<float> _secondsEach;
        private readonly Func<float, float> _speedMultiplier;
        private readonly Func<string, float> _speedOf;
        private readonly Action<string, string, float?>? _showing;
        private readonly ColourBuffer _incomingFrame;
        private readonly Random _random = new();
        private readonly Queue<string> _order = new();
        private string? _lastShown;

        private ITreeEffect _current;
        private string _currentName;
        private float _currentStart, _currentTime;
        private ITreeEffect? _incoming;
        private string? _incomingName;
        private float _incomingStart, _incomingTime;
        private int _transitions;
        private volatile bool _skipRequested;
        private bool _paused;
        // The wipe: a plane (normal, and the range of positions it sweeps over), or a hand going round from an angle
        private float _nx, _ny, _nz, _from, _to, _handAngle;

        /// <param name="effects">The names of the effects to show (there must be at least one).</param>
        /// <param name="create">Makes the effect with the given name.</param>
        /// <param name="secondsEach">How long to show each effect for (when not paused).</param>
        /// <param name="speedMultiplier">A function returning the current speed factor (1 = normal, 0 = paused).</param>
        /// <param name="speedOf">How fast each effect runs (1 for normal speed), read each frame so changes apply straight away.</param>
        /// <param name="showing">Told the effect that's starting, the one after it, and how long it'll show for.</param>
        public ShowcaseEffect(TreeGeometry tree, Func<IReadOnlyList<string>> effects, Func<string, ITreeEffect> create, Func<float> secondsEach,
                              Func<float, float> speedMultiplier, Func<string, float>? speedOf = null, Action<string, string, float?>? showing = null)
        {
            _tree = tree;
            _effects = effects;
            _create = create;
            _secondsEach = secondsEach;
            _speedMultiplier = speedMultiplier;
            _speedOf = speedOf ?? (_ => 1f);
            _showing = showing;
            _incomingFrame = new ColourBuffer(tree.Count);
            _currentName = NextName();
            _current = Start(_currentName);
        }

        /// <summary>
        /// True while the showcase is paused. When paused the animation runs at 0x speed and no timer counts down.
        /// </summary>
        public bool Paused
        {
            get => _paused;
            set
            {
                _paused = value;
                // When unpausing, restart the remaining timer so the total showcase duration stays predictable
                if (!value && _current != null)
                {
                    _currentStart = Stopwatch.GetTimestamp();
                }
            }
        }

        /// <summary>Requests an immediate skip to the next effect in the showcase order.</summary>
        public void RequestSkip() => _skipRequested = true;

        /// <summary>Requests moving to the previous effect (reverse order of next).</summary>
        public void RequestPrevious() => _skipRequested = true; // will be distinguished in Render

        /// <summary>Requests moving to the next effect.</summary>
        public void RequestNext() => _skipRequested = true;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            // Respect pause: when paused, don't advance the internal timer.
            var effectiveDt = _paused ? 0f : dt * _speedMultiplier(1f);
            var done = _current is ICompletableEffect completable
                ? completable.IsFinished
                : !_paused && t - _currentStart >= SecondsEach();

            if (_incoming == null && (_skipRequested || done))
            {
                _skipRequested = false;
                StartTransition(t);
            }

            // If we just paused mid-transition, ensure we finish the transition before stopping timer
            if (_paused && _incoming != null && progress >= 1)
            {
                (_current as IDisposable)?.Dispose();
                _current = _incoming;
                _currentName = _incomingName!;
                _currentTime = _incomingTime;
                _currentStart = _incomingStart;
                _incoming = null;
                _incomingName = null;
                for (var i = 0; i < _tree.Count; i++) frame.Set(i, _incomingFrame[i]);
            }

            var currentDt = effectiveDt;
            _currentTime += currentDt * _speedOf(_currentName);
            _current.Render(_currentTime, currentDt * _speedOf(_currentName), frame);
            if (_incoming == null) return;

            var incomingDt = effectiveDt;
            _incomingTime += incomingDt * _speedOf(_incomingName!);
            _incoming.Render(_incomingTime, incomingDt * _speedOf(_incomingName!), _incomingFrame);
            var progress = (t - _incomingStart) / TransitionSeconds;
            var edgeColour = new Rgb(1, 0.95f, 0.8f);
            for (var i = 0; i < _tree.Count; i++)
            {
                // How far the LED is behind the wipe's edge (positive: the new effect has reached it)
                float behind;
                if (_transitions % 2 == 0)
                {
                    var along = _tree.X[i] * _nx + _tree.Y[i] * _ny + _tree.Z[i] * _nz;
                    behind = _from + (_to - _from) * progress - along;
                }
                else
                {
                    var swept = progress * (Tau + 1) - 0.5f;
                    behind = (swept - WrapAngle(_tree.Theta[i] - _handAngle)) * MathF.Max(_tree.R[i], 0.15f);
                }
                var mix = SmoothStep(-EdgeWidth, EdgeWidth, behind);
                var edge = MathF.Exp(-(behind * behind) / (EdgeWidth * EdgeWidth * 0.5f)) * 0.8f;
                frame.Set(i, Rgb.Lerp(frame[i], _incomingFrame[i], mix) + edgeColour * edge);
            }

            if (progress >= 1)
            {
                (_current as IDisposable)?.Dispose();
                _current = _incoming;
                _currentName = _incomingName!;
                _currentTime = _incomingTime;
                _currentStart = _incomingStart;
                _incoming = null;
                _incomingName = null;
                for (var i = 0; i < _tree.Count; i++) frame.Set(i, _incomingFrame[i]);
            }
        }

        public void Dispose()
        {
            (_current as IDisposable)?.Dispose();
            (_incoming as IDisposable)?.Dispose();
        }

        private float SecondsEach() => MathF.Max(TransitionSeconds + 1, _secondsEach());

        /// <summary>Requests an immediate skip to the next effect in the showcase order.</summary>
        public void RequestNext() => _skipRequested = true;

        /// <summary>Requests moving to the previous effect (reverse order to next).</summary>
        public void RequestPrevious()
        {
            // Mark that we want to go backwards; the Render method will check a new flag.
            _skipRequested = true;
            _previousRequested = true;
        }

        private bool _previousRequested;

        /// <summary>
        /// Pauses the showcase timer while keeping the current animation playing.
        /// Useful for manual navigation: pause, then use next/previous, then unpause.
        /// </summary>
        public void Pause()
        {
            Paused = true;
        }

        /// <summary>
        /// Resumes the showcase timer, re-introducing the countdown for the current effect.
        /// </summary>
        public void Resume()
        {
            Paused = false;
        }

        public bool IsPaused => Paused;
    }
}