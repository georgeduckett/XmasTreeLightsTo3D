using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The phone is a magic wand: a glowing orb shows where it's pointing in the tree, trailing glitter as it moves. Hold the
    /// on-screen button to charge a spell (the orb swells, flickers and whitens) and let go to fire it: a burst of sparks and a
    /// shockwave from the orb, bigger the longer it was charged. A quick tap, or a sharp flick of the phone, fires a small one.
    /// With no phone connected the wand wanders over the tree, charging and firing by itself.
    /// Its colours: "Wand" (the orb), "Bursts" (the palette's colours, a different one for each burst, or the one colour
    /// they've been given) and "Glitter" (the trail and the gold sparkles in each burst).
    /// </summary>
    public sealed class MagicWandEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private const float ChargeSeconds = 1.4f;
        private const float FlickThreshold = 16f;     // m/s² of movement (on top of gravity) that counts as a flick
        private const float FlickCooldown = 0.45f;
        private const float SparkGravity = 0.7f;
        private const float SparkDrag = 2.4f;
        private const int MaxSparks = 900;

        private sealed class Spark
        {
            public Vector3 Position, Velocity;
            public float Age, Life;
            public Rgb Colour;
            public bool Glitter;
        }

        private sealed class Shockwave
        {
            public Vector3 Centre;
            public float Age, Speed, Life;
            public Rgb Colour;
        }

        private readonly List<Spark> _sparks = [];
        private readonly List<Shockwave> _waves = [];
        private readonly Random _random = new();
        private readonly float _orbRadius = MathF.Max(0.1f, tree.BaseRadius * 0.3f);
        private readonly float _sparkRadius = MathF.Max(0.08f, tree.BaseRadius * 0.2f);

        private Vector3 _orb;
        private bool _hasOrb;
        private float _charge;
        private bool _wasDown;
        private int? _lastPresses;
        private float _lastFlick = float.NegativeInfinity;
        private float _burstColourPosition;
        private float _trailDebt;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var control = new PhoneControl(tree, orientation());
            var snapshot = motion.Read();

            Vector3 aim;
            bool down;
            var fire = 0f; // the size of spell to fire this frame (0 for none)
            if (snapshot.IsLive)
            {
                aim = control.AimPoint(snapshot.PhoneTopDirection(orientation()) ?? -control.Towards);
                down = snapshot.ButtonDown;

                // A tap too quick to be seen held still fires a small spell
                var newPresses = _lastPresses is int last ? snapshot.ButtonPresses - last : 0;
                _lastPresses = snapshot.ButtonPresses;
                if (newPresses > 0 && !down && !_wasDown)
                {
                    fire = 0.2f;
                }

                if (snapshot.LinearAccelerationMagnitude() > FlickThreshold && t - _lastFlick > FlickCooldown && !down)
                {
                    _lastFlick = t;
                    fire = MathF.Max(fire, 0.45f);
                }
            }
            else
            {
                aim = control.AimPoint(control.DemoAim(t));
                // Charges for a while, then fires, again and again
                var cycle = Fract(t / 2.6f);
                down = cycle > 0.35f && cycle < 0.35f + 0.6f * (0.4f + 0.6f * Fract(MathF.Floor(t / 2.6f) * 0.618f));
                _lastPresses = null;
            }

            if (down)
            {
                _charge = MathF.Min(1f, _charge + dt / ChargeSeconds);
            }
            else if (_wasDown)
            {
                fire = MathF.Max(fire, MathF.Max(0.2f, _charge));
                _charge = 0f;
            }
            _wasDown = down;

            // The orb follows the aim smoothly, and leaves glitter behind as it moves
            var previousOrb = _orb;
            if (!_hasOrb)
            {
                _orb = aim;
                previousOrb = aim;
                _hasOrb = true;
            }
            else
            {
                _orb = Vector3.Lerp(_orb, aim, 1f - MathF.Exp(-dt * 16f));
            }

            var moved = Vector3.Distance(previousOrb, _orb);
            _trailDebt += dt * 10f + moved * 60f;
            var glitter = colours["Glitter"];
            while (_trailDebt >= 1f && _sparks.Count < MaxSparks)
            {
                _trailDebt -= 1f;
                var at = Vector3.Lerp(previousOrb, _orb, _random.NextSingle());
                _sparks.Add(new Spark
                {
                    Position = at + RandomInBall(_orbRadius * 0.5f),
                    Velocity = RandomInBall(0.25f) + new Vector3(0, 0, -0.1f),
                    Life = 0.4f + _random.NextSingle() * 0.6f,
                    Colour = _random.NextSingle() < 0.7f ? glitter : Rgb.Lerp(glitter, Rgb.White, 0.6f),
                    Glitter = true,
                });
            }
            _trailDebt = MathF.Min(_trailDebt, 1f);

            if (fire > 0f)
            {
                Fire(_orb, fire);
            }

            Simulate(dt);
            Draw(t, frame);
        }

        private void Fire(Vector3 at, float power)
        {
            _burstColourPosition = Fract(_burstColourPosition + 0.29f);
            var burstColour = colours.Through("Bursts", _burstColourPosition);
            var glitter = colours["Glitter"];
            var count = (int)(50 + 320 * power);
            var speed = 0.6f + 1.4f * power;
            for (var k = 0; k < count && _sparks.Count < MaxSparks; k++)
            {
                var direction = RandomUnit();
                var isGlitter = _random.NextSingle() < 0.2f;
                _sparks.Add(new Spark
                {
                    Position = at,
                    Velocity = direction * speed * (0.55f + 0.45f * _random.NextSingle()),
                    Life = 0.9f + 1.4f * power * (0.6f + 0.4f * _random.NextSingle()),
                    Colour = isGlitter ? glitter : Rgb.Lerp(burstColour, Rgb.White, 0.15f * _random.NextSingle()),
                    Glitter = isGlitter,
                });
            }
            _waves.Add(new Shockwave
            {
                Centre = at,
                Speed = 1.2f + 1.8f * power,
                Life = 0.35f + 0.35f * power,
                Colour = Rgb.Lerp(burstColour, Rgb.White, 0.35f),
            });
        }

        private void Simulate(float dt)
        {
            var drag = MathF.Exp(-dt * SparkDrag);
            for (var k = _sparks.Count - 1; k >= 0; k--)
            {
                var s = _sparks[k];
                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    _sparks.RemoveAt(k);
                    continue;
                }
                s.Velocity = s.Velocity * drag - new Vector3(0, 0, SparkGravity * dt);
                s.Position += s.Velocity * dt;
            }

            for (var k = _waves.Count - 1; k >= 0; k--)
            {
                _waves[k].Age += dt;
                if (_waves[k].Age >= _waves[k].Life) _waves.RemoveAt(k);
            }
        }

        private void Draw(float t, ColourBuffer frame)
        {
            frame.Clear();

            var sparkRadiusSq = _sparkRadius * _sparkRadius;
            foreach (var s in _sparks)
            {
                var fade = 1f - s.Age / s.Life;
                var brightness = fade * (0.6f + 0.4f * fade);
                if (s.Glitter)
                {
                    // Glitter twinkles
                    brightness *= 0.35f + 0.65f * Fract(MathF.Sin((s.Position.X + s.Age * 13f) * 91.7f) * 43758.5f);
                }
                if (brightness < 0.01f) continue;

                for (var i = 0; i < tree.Count; i++)
                {
                    var dSq = tree.DistanceSquared(i, s.Position.X, s.Position.Y, s.Position.Z);
                    if (dSq >= sparkRadiusSq) continue;
                    var glow = 1f - dSq / sparkRadiusSq;
                    frame.Add(i, s.Colour, glow * brightness * 0.8f);
                }
            }

            foreach (var w in _waves)
            {
                var radius = w.Age * w.Speed;
                var thickness = _sparkRadius * 1.3f;
                var fade = 1f - w.Age / w.Life;
                for (var i = 0; i < tree.Count; i++)
                {
                    var d = MathF.Sqrt(tree.DistanceSquared(i, w.Centre.X, w.Centre.Y, w.Centre.Z));
                    var shell = 1f - MathF.Abs(d - radius) / thickness;
                    if (shell > 0f) frame.Add(i, w.Colour, shell * fade * 0.9f);
                }
            }

            // The orb: swelling, flickering and whitening as it charges
            var wand = colours["Wand"];
            var radius2 = _orbRadius * (1f + 1.2f * _charge);
            var flicker = _charge > 0f ? 0.8f + 0.2f * MathF.Sin(t * (25f + 30f * _charge)) : 0.85f + 0.15f * MathF.Sin(t * 4f);
            var orbColour = Rgb.Lerp(wand, Rgb.White, 0.6f * _charge);
            var radiusSq = radius2 * radius2;
            for (var i = 0; i < tree.Count; i++)
            {
                var dSq = tree.DistanceSquared(i, _orb.X, _orb.Y, _orb.Z);
                if (dSq >= radiusSq) continue;
                var glow = 1f - MathF.Sqrt(dSq) / radius2;
                frame.Add(i, orbColour, (0.4f + glow * 0.9f) * flicker * (0.8f + 0.5f * _charge));
            }
        }

        private Vector3 RandomUnit()
        {
            var z = _random.NextSingle() * 2f - 1f;
            var angle = _random.NextSingle() * Tau;
            var r = MathF.Sqrt(1f - z * z);
            return new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), z);
        }

        private Vector3 RandomInBall(float radius) => RandomUnit() * radius * MathF.Cbrt(_random.NextSingle());
    }
}
