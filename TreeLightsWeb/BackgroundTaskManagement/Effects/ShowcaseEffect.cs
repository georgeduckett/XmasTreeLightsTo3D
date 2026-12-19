using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Holds the Showcase's shuffled order (rebuilt on startup and whenever settings change) so next and previous simply
    /// step forward and backward through a circular list.
    /// </summary>
    public sealed class ShowcaseOrder
    {
        private readonly object _lock = new();
        private readonly Random _random = new();
        private List<string> _order = [];
        private int _index = -1;

        public void Rebuild(IReadOnlyList<string> effects)
        {
            lock (_lock)
            {
                var current = _index >= 0 && _index < _order.Count ? _order[_index] : null;
                _order = effects.OrderBy(_ => _random.Next()).ToList();
                _index = current != null ? _order.IndexOf(current) : -1;
            }
        }

        public string MoveNext()
        {
            lock (_lock)
            {
                _index = (_index + 1) % _order.Count;
                return _order[_index];
            }
        }

        public string MovePrevious()
        {
            lock (_lock)
            {
                _index = _index <= 0 ? _order.Count - 1 : _index - 1;
                return _order[_index];
            }
        }

        public string PeekNext()
        {
            lock (_lock)
            {
                return _order[(_index + 1) % _order.Count];
            }
        }
    }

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

        private readonly object _stateLock = new();
        private readonly TreeGeometry _tree;
        private readonly Func<IReadOnlyList<string>> _effects;
        private readonly Func<string, ITreeEffect> _create;
        private readonly Func<float> _secondsEach;
        private readonly Func<string, float> _speedOf;
        private readonly Action<string, string, float?, bool>? _showing;
        private readonly ColourBuffer _incomingFrame;
        private readonly Random _random = new();
        private readonly ShowcaseOrder _order;

        private ITreeEffect _current;
        private string _currentName;
        private float _currentStart, _currentTime;
        private ITreeEffect? _incoming;
        private string? _incomingName;
        private float _incomingStart, _incomingTime;
        private int _transitions;
        private int _pendingStep;
        private TaskCompletionSource? _stepCompleted;
        private bool _paused;
        private bool _pauseChanged;
        // The wipe: a plane (normal, and the range of positions it sweeps over), or a hand going round from an angle
        private float _nx, _ny, _nz, _from, _to, _handAngle;

        /// <param name="effects">The names of the effects to show (there must be at least one).</param>
        /// <param name="create">Makes the effect with the given name.</param>
        /// <param name="secondsEach">How long to show each effect for.</param>
        /// <param name="speedOf">How fast each effect runs (1 for normal speed), read each frame so changes apply straight away.</param>
        /// <param name="showing">Told the effect that's starting, the one after it, how long it'll show for (null if untimed/paused), and whether the showcase is paused.</param>
        /// <param name="order">Shared order/history so previous reverses next across restarts.</param>
        /// <param name="startPaused">Whether to start paused (no timer).</param>
        /// <param name="stepDirection">Negative to start on the previous effect, zero or positive for the next.</param>
        public ShowcaseEffect(TreeGeometry tree, Func<IReadOnlyList<string>> effects, Func<string, ITreeEffect> create, Func<float> secondsEach,
                              Func<string, float>? speedOf = null, Action<string, string, float?, bool>? showing = null,
                              ShowcaseOrder? order = null, bool startPaused = false, int stepDirection = 0)
        {
            _tree = tree;
            _effects = effects;
            _create = create;
            _secondsEach = secondsEach;
            _speedOf = speedOf ?? (_ => 1f);
            _showing = showing;
            if (order == null)
            {
                _order = new ShowcaseOrder();
                _order.Rebuild(_effects());
            }
            else
            {
                _order = order;
            }
            _paused = startPaused;
            _incomingFrame = new ColourBuffer(tree.Count);
            _currentName = stepDirection < 0 ? _order.MovePrevious() : _order.MoveNext();
            _current = Start(_currentName, _paused);
        }

        public bool IsPaused
        {
            get { lock (_stateLock) return _paused; }
        }

        public void Render(float t, float dt, ColourBuffer frame)
        {
            int pendingStep;
            TaskCompletionSource? stepCompleted;
            bool paused;
            bool pauseChanged;
            lock (_stateLock)
            {
                pendingStep = _pendingStep;
                _pendingStep = 0;
                stepCompleted = _stepCompleted;
                _stepCompleted = null;
                paused = _paused;
                pauseChanged = _pauseChanged;
                _pauseChanged = false;
                if (pauseChanged && !paused) _currentStart = t;
            }

            if (pauseChanged)
            {
                NotifyShowing(_incomingName ?? _currentName, _incoming ?? _current, paused);
            }

            var isFinished = _current is ICompletableEffect completable && completable.IsFinished;
            if (paused && isFinished && pendingStep == 0 && _incoming == null)
            {
                (_current as IDisposable)?.Dispose();
                _current = _create(_currentName);
                _currentTime = 0;
                _currentStart = t;
            }

            var done = !paused && (_current is ICompletableEffect
                ? isFinished
                : t - _currentStart >= SecondsEach());

            if (pendingStep != 0)
            {
                if (_incoming != null)
                {
                    PromoteIncoming();
                }
                StartTransition(t, forward: pendingStep > 0, paused: paused);
                stepCompleted?.TrySetResult();
            }
            else if (_incoming == null && done)
            {
                StartTransition(t, forward: true, paused: false);
            }

            var currentDt = dt * _speedOf(_currentName);
            _currentTime += currentDt;
            _current.Render(_currentTime, currentDt, frame);
            if (_incoming == null) return;

            var incomingDt = dt * _speedOf(_incomingName!);
            _incomingTime += incomingDt;
            _incoming.Render(_incomingTime, incomingDt, _incomingFrame);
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
                PromoteIncoming();
                for (var i = 0; i < _tree.Count; i++) frame.Set(i, _incomingFrame[i]);
            }
        }

        public void Dispose()
        {
            TaskCompletionSource? stepCompleted;
            lock (_stateLock)
            {
                stepCompleted = _stepCompleted;
                _stepCompleted = null;
            }
            stepCompleted?.TrySetResult();
            (_current as IDisposable)?.Dispose();
            (_incoming as IDisposable)?.Dispose();
        }

        private float SecondsEach() => MathF.Max(TransitionSeconds + 1, _secondsEach());

        /// <summary>Requests an immediate skip to the next effect in the showcase order.</summary>
        public void RequestSkip() => RequestStep(forward: true);

        /// <summary>Requests an immediate transition to the next or previous effect in the showcase order.</summary>
        public Task RequestStep(bool forward)
        {
            lock (_stateLock)
            {
                _pendingStep = forward ? 1 : -1;
                _stepCompleted ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                return _stepCompleted.Task;
            }
        }

        /// <summary>Pauses (no timer, keeps playing current animation) or unpauses (re-introduces timer) the showcase.</summary>
        public void SetPaused(bool paused)
        {
            string name;
            ITreeEffect effect;
            lock (_stateLock)
            {
                if (_paused == paused) return;
                _paused = paused;
                _pauseChanged = true;
                name = _incomingName ?? _currentName;
                effect = _incoming ?? _current;
            }
            NotifyShowing(name, effect, paused);
        }

        private ITreeEffect Start(string name, bool paused)
        {
            var effect = _create(name);
            NotifyShowing(name, effect, paused);
            return effect;
        }

        private void NotifyShowing(string name, ITreeEffect effect, bool paused)
        {
            float? seconds = paused || effect is ICompletableEffect ? null : SecondsEach();
            _showing?.Invoke(name, _order.PeekNext(), seconds, paused);
        }

        private void PromoteIncoming()
        {
            (_current as IDisposable)?.Dispose();
            lock (_stateLock)
            {
                _current = _incoming!;
                _currentName = _incomingName!;
                _currentTime = _incomingTime;
                _currentStart = _incomingStart;
                _incoming = null;
                _incomingName = null;
            }
        }

        private void StartTransition(float t, bool forward, bool paused)
        {
            var nextName = forward ? _order.MoveNext() : _order.MovePrevious();
            var nextEffect = Start(nextName, paused);
            lock (_stateLock)
            {
                _incomingName = nextName;
                _incoming = nextEffect;
                _incomingTime = 0;
                _incomingStart = t;
            }
            _transitions++;
            if (_transitions % 2 == 0)
            {
                // A plane tilted at a random angle (not too near horizontal or vertical) sweeping right across the tree
                var azimuth = _random.NextSingle() * Tau;
                var elevation = (_random.NextSingle() * 2 - 1) * 0.6f;
                _nx = MathF.Cos(elevation) * MathF.Cos(azimuth);
                _ny = MathF.Cos(elevation) * MathF.Sin(azimuth);
                _nz = MathF.Sin(elevation);
                float min = float.MaxValue, max = float.MinValue;
                for (var i = 0; i < _tree.Count; i++)
                {
                    var along = _tree.X[i] * _nx + _tree.Y[i] * _ny + _tree.Z[i] * _nz;
                    min = MathF.Min(min, along);
                    max = MathF.Max(max, along);
                }
                (_from, _to) = (min - 2 * EdgeWidth, max + 2 * EdgeWidth);
            }
            else
            {
                _handAngle = _random.NextSingle() * Tau;
            }
        }
    }
}
