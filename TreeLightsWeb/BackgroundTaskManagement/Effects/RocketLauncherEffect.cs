using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Fireworks you aim: a small marker shows where the phone is pointing on the tree. Tap the on-screen button (or flick the
    /// phone) to launch a rocket from the base of the tree, which climbs to that spot, trailing sparks, and bursts there.
    /// Hold the button to load a bigger shell (the launch pad glows brighter) and let go to launch it: big ones burst wider
    /// and crackle with a second burst of glitter. Several rockets can be in the air at once.
    /// With no phone connected it launches rockets at the tree by itself.
    /// Its colours: "Rocket" (the rocket and the aim marker), "Bursts" (the palette's colours, a different one for each
    /// firework, or the one colour they've been given), "Gold" (glitter and crackle) and "Embers" (rocket trails and what
    /// sparks fade to).
    /// </summary>
    public sealed class RocketLauncherEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private sealed class Rocket
        {
            public Vector3 From, To;
            public float Age, Flight, Power, Wobble;
            public Rgb Colour;
            public Vector3 Position;
        }

        private sealed class Crackle
        {
            public Vector3 At;
            public float When, Power;
        }

        private readonly PhoneTrigger _trigger = new(tree, motion, orientation, chargeSeconds: 1.2f);
        private readonly SparkSystem _sparks = new(tree, maxSparks: 1400);
        private readonly List<Rocket> _rockets = [];
        private readonly List<Crackle> _crackles = [];
        private readonly float _markerRadius = MathF.Max(0.08f, tree.BaseRadius * 0.18f);
        private float _burstColourPosition;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var fire = _trigger.Update(t, dt, demoDown: time => Fract(time / 1.7f) > 0.8f - 0.5f * Fract(MathF.Floor(time / 1.7f) * 0.37f));
            var control = _trigger.Control;
            Rgb rocketColour = colours["Rocket"], gold = colours["Gold"], embers = colours["Embers"];

            // The launch pad: the bottom of the tree on the side facing the person
            var pad = control.KeepInside(control.Towards * tree.BaseRadius + new Vector3(0, 0, tree.ZMax * 0.03f), 0.95f);

            if (fire > 0f)
            {
                _burstColourPosition = Fract(_burstColourPosition + 0.29f);
                var to = _trigger.Aim;
                _rockets.Add(new Rocket
                {
                    From = pad,
                    To = to,
                    Position = pad,
                    Flight = 0.35f + 0.25f * Vector3.Distance(pad, to),
                    Power = 0.35f + 0.65f * fire,
                    Wobble = _sparks.Random.NextSingle() * Tau,
                    Colour = colours.Through("Bursts", _burstColourPosition),
                });
            }

            for (var k = _rockets.Count - 1; k >= 0; k--)
            {
                var r = _rockets[k];
                r.Age += dt;
                var f = Clamp01(r.Age / r.Flight);
                // Climbs in a curve (up first, then across), with a little wobble
                var eased = 1f - (1f - f) * (1f - f);
                var position = Vector3.Lerp(r.From, r.To, eased);
                position.Z = r.From.Z + (r.To.Z - r.From.Z) * MathF.Sqrt(f);
                position += control.Right * (MathF.Sin(r.Age * 30f + r.Wobble) * 0.02f);
                var previous = r.Position;
                r.Position = position;

                // Trail of embers
                for (var s = 0; s < 5; s++)
                {
                    _sparks.Add(new SparkSystem.Spark
                    {
                        Position = Vector3.Lerp(previous, position, _sparks.Random.NextSingle()),
                        Velocity = _sparks.RandomInBall(0.15f) - new Vector3(0, 0, 0.2f),
                        Life = 0.3f + 0.4f * _sparks.Random.NextSingle(),
                        Colour = Rgb.Lerp(rocketColour, embers, 0.5f),
                        FadeTo = embers,
                    });
                }

                if (f >= 1f)
                {
                    _sparks.Burst(r.To, r.Colour, r.Power > 0.5f ? gold : null, r.Power);
                    if (r.Power > 0.6f)
                    {
                        _crackles.Add(new Crackle { At = r.To, When = t + 0.45f, Power = r.Power });
                    }
                    _rockets.RemoveAt(k);
                }
            }

            // Big shells crackle: little pops of gold scattered round where they burst
            for (var k = _crackles.Count - 1; k >= 0; k--)
            {
                var c = _crackles[k];
                if (t < c.When) continue;
                for (var n = 0; n < (int)(10 * c.Power); n++)
                {
                    var at = c.At + _sparks.RandomInBall(tree.BaseRadius * 0.9f * c.Power);
                    for (var s = 0; s < 6; s++)
                    {
                        _sparks.Add(new SparkSystem.Spark
                        {
                            Position = at,
                            Velocity = _sparks.RandomUnit() * 0.5f,
                            Life = 0.25f + 0.2f * _sparks.Random.NextSingle(),
                            Colour = Rgb.Lerp(gold, Rgb.White, 0.5f),
                            Glitter = true,
                        });
                    }
                }
                _crackles.RemoveAt(k);
            }

            _sparks.Simulate(dt);
            frame.Clear();
            _sparks.Draw(frame);

            foreach (var r in _rockets)
            {
                SparkSystem.Glow(tree, frame, r.Position, _markerRadius * 1.5f, Rgb.Lerp(rocketColour, Rgb.White, 0.4f), 1.5f);
            }

            // The aim marker, and the launch pad glowing as a shell is loaded
            var pulse = 0.5f + 0.2f * MathF.Sin(t * 6f);
            SparkSystem.Glow(tree, frame, _trigger.Aim, _markerRadius, rocketColour, pulse * 0.6f);
            var charge = _trigger.Charge;
            if (charge > 0f)
            {
                SparkSystem.Glow(tree, frame, pad, _markerRadius * (1.2f + 1.5f * charge),
                                 Rgb.Lerp(embers, Rgb.White, charge * 0.6f), 0.5f + charge * (0.8f + 0.3f * MathF.Sin(t * 30f)));
            }
        }
    }
}
