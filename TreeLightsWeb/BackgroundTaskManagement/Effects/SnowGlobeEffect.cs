using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The tree is a snow globe held in the phone: snow and glitter drift down to whichever way is "down" for the phone (held
    /// upright facing the tree, down is down; tip it to one side and everything slides that way), and shaking the phone
    /// throws it all about, swirling, the way a real snow globe does. Tapping the on-screen button gives it a shake too.
    /// Only needs the accelerometer, so it works on phones that don't report which way they're facing.
    /// With no phone connected the globe rocks gently and gets a shake every so often.
    /// Its colours: "Snow", "Glitter" (the palette's colours, or the one colour they've been given) and "Water" (a faint
    /// glow through the whole tree).
    /// </summary>
    public sealed class SnowGlobeEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private const int SnowCount = 110;
        private const int GlitterCount = 45;
        private const float Gravity = 1.1f;          // tree units/s² (the tree is about 2 wide)
        private const float WaterDrag = 2.2f;        // per second: the water slows everything down
        private const float Inertia = 0.5f;          // how much a jolt of the phone (in m/s²) throws things about
        private const float DemoShakeEvery = 9f;

        private sealed class Flake
        {
            public Vector3 Position, Velocity;
            public bool Glitter;
            public float Phase, ColourPosition;
        }

        private readonly List<Flake> _flakes = [];
        private readonly Random _random = new();
        private readonly float _flakeRadius = MathF.Max(0.1f, tree.BaseRadius * 0.28f);

        private bool _started;
        private Vector3 _gravityPhone = Vector3.UnitY;   // the phone's estimate of "up", in its own axes, smoothed
        private float _swirl;                            // how stirred up the water is (dies away)
        private int? _lastPresses;
        private float _nextDemoShake = 2f;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var control = new PhoneControl(tree, orientation());
            if (!_started)
            {
                Start(control);
                _started = true;
            }

            var snapshot = motion.Read();
            var jolt = Vector3.Zero;
            Vector3 down;
            if (snapshot.IsLive && snapshot.TryGetUpVector(out var upPhone))
            {
                var raw = new Vector3(snapshot.AccelX, snapshot.AccelY, snapshot.AccelZ);
                // A slowly-followed "up" gives which way gravity is; what's left over is the phone being moved about
                _gravityPhone = Vector3.Normalize(Vector3.Lerp(_gravityPhone, upPhone, 1f - MathF.Exp(-dt * 5f)));
                var movement = raw - _gravityPhone * 9.81f;
                jolt = -control.FromPhoneAxes(movement) * Inertia;
                down = -control.FromPhoneAxes(_gravityPhone);
                _swirl = MathF.Max(_swirl, MathF.Min(1.5f, (movement.Length() - 3f) / 10f));

                var newPresses = _lastPresses is int last ? snapshot.ButtonPresses - last : 0;
                _lastPresses = snapshot.ButtonPresses;
                if (newPresses > 0) Shake(1f);
            }
            else
            {
                // The globe rocks gently from side to side, with a shake now and then
                var tilt = MathF.Sin(t * 0.45f) * 0.6f;
                var lean = MathF.Sin(t * 0.31f + 1f) * 0.3f;
                down = Vector3.Normalize(new Vector3(MathF.Sin(tilt), MathF.Sin(lean), -MathF.Cos(tilt) * MathF.Cos(lean)));
                if (t >= _nextDemoShake)
                {
                    Shake(1f);
                    _nextDemoShake = t + DemoShakeEvery;
                }
                _lastPresses = null;
            }

            _swirl *= MathF.Exp(-dt * 0.7f);
            Simulate(t, dt, down, jolt, control);
            Draw(t, frame);
        }

        private void Start(PhoneControl control)
        {
            for (var k = 0; k < SnowCount + GlitterCount; k++)
            {
                var z = tree.ZMax * MathF.Pow(_random.NextSingle(), 2f) * 0.3f;
                var angle = _random.NextSingle() * Tau;
                var r = tree.ConeRadius(z) * MathF.Sqrt(_random.NextSingle());
                _flakes.Add(new Flake
                {
                    Position = new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), z),
                    Glitter = k >= SnowCount,
                    Phase = _random.NextSingle() * Tau,
                    ColourPosition = _random.NextSingle(),
                });
            }
        }

        private void Shake(float strength)
        {
            _swirl = MathF.Max(_swirl, strength);
            foreach (var f in _flakes)
            {
                f.Velocity += new Vector3(_random.NextSingle() - 0.5f, _random.NextSingle() - 0.5f, _random.NextSingle() * 0.8f + 0.2f)
                              * (2.8f * strength);
            }
        }

        private void Simulate(float t, float dt, Vector3 down, Vector3 jolt, PhoneControl control)
        {
            var drag = MathF.Exp(-dt * WaterDrag);
            foreach (var f in _flakes)
            {
                // Stirred-up water swirls round the trunk and churns
                var p = f.Position;
                var swirlForce = Vector3.Zero;
                if (_swirl > 0.01f)
                {
                    var tangent = new Vector3(-p.Y, p.X, 0f);
                    var churn = new Vector3(
                        Noise(p.X * 2f + t, p.Y * 2f, p.Z * 2f) - 0.5f,
                        Noise(p.X * 2f, p.Y * 2f + t, p.Z * 2f + 7f) - 0.5f,
                        Noise(p.X * 2f + 3f, p.Y * 2f, p.Z * 2f + t) - 0.5f);
                    swirlForce = (tangent * 2.2f + churn * 9f) * _swirl;
                }

                // Glitter is a little heavier than snow, so sinks faster
                var weight = f.Glitter ? 1.3f : 1f;
                f.Velocity = f.Velocity * drag + (down * (Gravity * weight) + swirlForce + jolt) * dt;
                f.Position += f.Velocity * dt;

                // Keep it inside the globe (the tree's cone), losing most of its speed against the glass
                var inside = control.KeepInside(f.Position, 1.02f);
                var pushed = inside - f.Position;
                if (pushed.LengthSquared() > 1e-10f)
                {
                    var normal = Vector3.Normalize(pushed);
                    var into = Vector3.Dot(f.Velocity, normal);
                    if (into < 0f) f.Velocity -= normal * (into * 1.25f);
                    f.Velocity *= 0.92f;
                    f.Position = inside;
                }
            }
        }

        private void Draw(float t, ColourBuffer frame)
        {
            var water = colours["Water"];
            var snow = colours["Snow"];
            for (var i = 0; i < tree.Count; i++) frame.Set(i, water * (0.6f + 0.4f * _swirl));

            var radiusSq = _flakeRadius * _flakeRadius;
            foreach (var f in _flakes)
            {
                var speed = f.Velocity.Length();
                Rgb colour;
                float brightness;
                if (f.Glitter)
                {
                    colour = colours.Through("Glitter", f.ColourPosition);
                    // Glitter catches the light as it tumbles
                    brightness = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(t * (5f + 10f * MathF.Min(1f, speed)) + f.Phase), 4f);
                }
                else
                {
                    colour = snow;
                    brightness = 0.45f + 0.35f * MathF.Min(1f, speed * 1.5f);
                }

                var p = f.Position;
                for (var i = 0; i < tree.Count; i++)
                {
                    var dSq = tree.DistanceSquared(i, p.X, p.Y, p.Z);
                    if (dSq >= radiusSq) continue;
                    frame.Add(i, colour, (1f - dSq / radiusSq) * brightness);
                }
            }
        }
    }
}
