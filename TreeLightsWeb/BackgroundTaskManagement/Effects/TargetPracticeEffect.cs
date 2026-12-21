using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// A shooting game: glowing targets pop up on the front of the tree, and you point the phone and tap the on-screen button
    /// (or flick the phone) to blast them before they fade away. A small crosshair shows where you're pointing. Quick hits
    /// score more, and hits in a row build a combo; misses break it. Targets come faster as the round goes on. After a
    /// countdown (the tree pulses three times) a round lasts <see cref="RoundSeconds"/> seconds; then the tree pulses softly twice and
    /// a tap starts another. The phone's page shows the score, time left and best score (see <see cref="PhoneGameStatus"/>).
    /// With no phone connected it plays itself.
    /// Its colours: "Targets" (the palette's colours, or the one colour they've been given), "Crosshair" and "Miss".
    /// </summary>
    public sealed class TargetPracticeEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        public const float RoundSeconds = 45f;
        private const float CountdownSeconds = 3f;
        private const float RestartDelay = 1.5f;

        private enum State { Countdown, Playing, Over }

        private sealed class Target
        {
            public Vector3 Centre;
            public float Born, Life;
            public Rgb Colour;
        }

        private readonly PhoneTrigger _trigger = new(tree, motion, orientation, chargeSeconds: 0.3f);
        private readonly SparkSystem _sparks = new(tree);
        private readonly List<Target> _targets = [];
        private readonly float _targetRadius = MathF.Max(0.12f, tree.BaseRadius * 0.36f);
        private readonly float _crosshairRadius = MathF.Max(0.07f, tree.BaseRadius * 0.14f);

        private State _state = State.Countdown;
        private float _stateStart;
        private float _nextSpawn;
        private float _colourPosition;
        private int _score, _hits, _misses, _combo;
        private string _message = "Get ready!";
        private float _lastShot = float.NegativeInfinity;
        private Vector3? _demoTarget;
        private int[]? _frontLeds;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var fire = _trigger.Update(t, dt, demoAim: DemoAim, demoDown: _ => false);
            if (!_trigger.IsLive && _state == State.Playing && t - _lastShot > 0.75f && _demoTarget != null)
            {
                // The demo shoots at a target once it's had time to line up on it
                fire = 1f;
            }

            var age = t - _stateStart;
            switch (_state)
            {
                case State.Countdown:
                    if (age >= CountdownSeconds)
                    {
                        _state = State.Playing;
                        _stateStart = t;
                        _nextSpawn = t;
                        _message = "Go!";
                    }
                    break;
                case State.Playing:
                    Play(t, fire);
                    if (age >= RoundSeconds)
                    {
                        _state = State.Over;
                        _stateStart = t;
                        _targets.Clear();
                        _message = $"Time! You scored {_score}.";
                    }
                    break;
                case State.Over:
                    if (fire > 0f && age > RestartDelay || !_trigger.IsLive && age > 5f)
                    {
                        _state = State.Countdown;
                        _stateStart = t;
                        _score = _hits = _misses = _combo = 0;
                        _message = "Get ready!";
                    }
                    break;
            }

            var secondsLeft = _state == State.Playing ? RoundSeconds - (t - _stateStart) : _state == State.Countdown ? RoundSeconds : 0;
            motion.Game.Update(_state switch { State.Countdown => "countdown", State.Playing => "playing", _ => "over" },
                               _score, secondsLeft, _hits, _misses, _combo, _message,
                               game: nameof(TreePatterns.TargetPractice));

            _sparks.Simulate(dt);
            Draw(t, frame);
        }

        private void Play(float t, float fire)
        {
            var progress = Clamp01((t - _stateStart) / RoundSeconds);

            // Targets that weren't hit in time escape
            for (var k = _targets.Count - 1; k >= 0; k--)
            {
                var target = _targets[k];
                if (t - target.Born >= target.Life)
                {
                    _sparks.Burst(target.Centre, colours["Miss"], null, 0f, 0.4f);
                    _targets.RemoveAt(k);
                    _combo = 0;
                    _message = "One got away!";
                }
            }

            // New targets, more of them and faster as the round goes on
            var maxTargets = 2 + (int)(progress * 3f);
            if (t >= _nextSpawn && _targets.Count < maxTargets)
            {
                Spawn(t, progress);
                _nextSpawn = t + 0.9f - 0.5f * progress + _sparks.Random.NextSingle() * 0.6f;
            }

            if (fire <= 0f) return;
            _lastShot = t;

            // Hit whichever target the line the phone's pointing along passes closest to (if near enough)
            var hand = _trigger.Control.Hand;
            var direction = _trigger.Direction;
            Target? best = null;
            var bestDistance = _targetRadius * 1.2f;
            foreach (var target in _targets)
            {
                var r = target.Centre - hand;
                var along = MathF.Max(0f, Vector3.Dot(r, direction));
                var distance = (r - direction * along).Length();
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = target;
                }
            }

            if (best == null)
            {
                _misses++;
                _combo = 0;
                _message = "Miss!";
                _sparks.Burst(_trigger.Aim, colours["Miss"], null, 0f, 0.3f);
                return;
            }

            _targets.Remove(best);
            _hits++;
            _combo++;
            var quick = (t - best.Born) < best.Life / 3f;
            var points = (quick ? 3 : 1) * Math.Min(_combo, 5);
            _score += points;
            _message = (quick ? "Quick hit! +" : "Hit! +") + points + (_combo > 1 ? $" (combo x{Math.Min(_combo, 5)})" : "");
            _sparks.Burst(best.Centre, best.Colour, Rgb.White, quick ? 0.7f : 0.45f);
        }

        private void Spawn(float t, float progress)
        {
            // Somewhere on the side of the tree facing the person, not too near the very top or bottom, and not on top of another
            var towards = _trigger.Control.Towards;
            _frontLeds ??= Enumerable.Range(0, tree.Count)
                .Where(i => tree.Height[i] > 0.1f && tree.Height[i] < 0.85f && tree.R[i] > 1e-3f &&
                            (tree.X[i] * towards.X + tree.Y[i] * towards.Y) / tree.R[i] > 0.35f)
                .ToArray();
            if (_frontLeds.Length == 0) return;

            for (var attempt = 0; attempt < 12; attempt++)
            {
                var led = _frontLeds[_sparks.Random.Next(_frontLeds.Length)];
                var centre = tree.Coordinates[led];
                if (_targets.Any(o => Vector3.Distance(o.Centre, centre) < _targetRadius * 2.2f)) continue;
                _colourPosition = Fract(_colourPosition + 0.29f);
                _targets.Add(new Target
                {
                    Centre = centre,
                    Born = t,
                    Life = 3.4f - 1.8f * progress,
                    Colour = colours.Through("Targets", _colourPosition),
                });
                return;
            }
        }

        private void Draw(float t, ColourBuffer frame)
        {
            frame.Clear();
            var age = t - _stateStart;

            if (_state == State.Countdown)
            {
                // Three pulses, the last brightest, then go
                var beat = age - MathF.Floor(age);
                var level = MathF.Exp(-beat * 6f) * (0.25f + 0.15f * MathF.Floor(age));
                var colour = colours.Through("Targets", 0f);
                for (var i = 0; i < tree.Count; i++) frame.Set(i, colour * level);
            }
            else if (_state == State.Over)
            {
                // Two soft pulses of one colour, then dark until the next round
                var level = age < 2f ? 0.45f * MathF.Pow(MathF.Sin(age * MathF.PI), 2f) : 0f;
                var colour = colours.Through("Targets", 0f);
                for (var i = 0; i < tree.Count; i++) frame.Set(i, colour * level);
            }

            foreach (var target in _targets)
            {
                var life = (t - target.Born) / target.Life;
                // A bright core with a ring round it, pulsing; blinking as it's about to escape
                var blink = life > 0.7f && Fract(t * (4f + 10f * life)) < 0.35f ? 0.3f : 1f;
                var pulse = 0.85f + 0.15f * MathF.Sin(t * 8f);
                var grow = MathF.Min(1f, (t - target.Born) * 6f);
                var radius = _targetRadius * grow;
                for (var i = 0; i < tree.Count; i++)
                {
                    var d = MathF.Sqrt(tree.DistanceSquared(i, target.Centre.X, target.Centre.Y, target.Centre.Z));
                    if (d >= radius) continue;
                    var f = d / radius;
                    var level = f < 0.35f ? 1f : f > 0.7f ? 0.8f : 0.15f;
                    frame.Add(i, f < 0.35f ? Rgb.Lerp(target.Colour, Rgb.White, 0.4f) : target.Colour, level * pulse * blink);
                }
            }

            _sparks.Draw(frame);

            if (_state != State.Countdown)
            {
                SparkSystem.Glow(tree, frame, _trigger.Aim, _crosshairRadius, colours["Crosshair"], 0.7f);
            }
        }

        /// <summary>For the demo: drift towards the oldest target (or wander if there isn't one).</summary>
        private Vector3 DemoAim(float t)
        {
            var control = _trigger.Control;
            var oldest = _targets.OrderBy(o => o.Born).FirstOrDefault();
            _demoTarget = oldest?.Centre;
            if (oldest == null) return control.DemoAim(t);
            var wanted = Vector3.Normalize(oldest.Centre - control.Hand);
            return Vector3.Normalize(Vector3.Lerp(_trigger.Direction, wanted, 0.12f));
        }
    }
}
