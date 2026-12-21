using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Call down lightning where you point: static crackles round the spot the phone is pointing at on the tree. Tap the
    /// on-screen button (or flick the phone) and a bolt forks down from the top of the tree to that spot, flashing like the
    /// Lightning animation's, with a few sparks where it hits. Hold the button to build up charge (the crackling grows) and
    /// let go for a bigger strike: more branches, a thicker bolt and a slower fade.
    /// With no phone connected it strikes the tree by itself.
    /// Its colours: "Bolt" (the bolt and the flash) and "Impact" (the sparks where it hits).
    /// </summary>
    public sealed class LightningStrikeEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private readonly PhoneTrigger _trigger = new(tree, motion, orientation, chargeSeconds: 1.5f);
        private readonly SparkSystem _sparks = new(tree);
        private readonly float[] _bolt = new float[tree.Count];      // how strongly each light is part of the latest bolt
        private readonly float[] _static = new float[tree.Count];
        private readonly Random _random = new();
        private readonly float _staticRadius = MathF.Max(0.12f, tree.BaseRadius * 0.35f);

        private float _strikeTime = float.NegativeInfinity;
        private float _strikePower;
        private int _steps;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            _ = tree.Neighbours;
            var fire = _trigger.Update(t, dt);
            var aim = _trigger.Aim;
            var charge = _trigger.Charge;
            Rgb boltColour = colours["Bolt"], impact = colours["Impact"];

            if (fire > 0f && tree.Count > 0)
            {
                Strike(aim, fire);
                _strikeTime = t;
                _strikePower = fire;
                // A few sparks where it hits
                for (var n = 0; n < 12 + (int)(fire * 30f); n++)
                {
                    _sparks.Add(new SparkSystem.Spark
                    {
                        Position = aim,
                        Velocity = _sparks.RandomUnit() * (0.3f + 0.5f * _sparks.Random.NextSingle()),
                        Life = 0.3f + 0.4f * _sparks.Random.NextSingle(),
                        Colour = impact,
                    });
                }
            }

            // The flash, as the Lightning animation's: a strike, a flicker and a second strike, then fading away
            // (a little slower for a bigger strike)
            var age = t - _strikeTime;
            var boltLevel = age < 0.07f ? 1f : age < 0.14f ? 0.25f : age < 0.2f ? 0.9f
                          : MathF.Exp(-(age - 0.2f) * (3.5f - 1.5f * _strikePower));

            // Static crackling round the aim point, growing as it charges
            var crackleChance = dt * (2f + 20f * charge);
            var staticDecay = MathF.Exp(-dt * 14f);
            var staticRadius = _staticRadius * (1f + charge);
            var staticRadiusSq = staticRadius * staticRadius;

            _sparks.Simulate(dt);
            frame.Clear();
            for (var i = 0; i < tree.Count; i++)
            {
                var crackle = _static[i] * staticDecay;
                if (tree.DistanceSquared(i, aim.X, aim.Y, aim.Z) < staticRadiusSq && _random.NextSingle() < crackleChance)
                {
                    crackle = 0.5f + 0.5f * _random.NextSingle();
                }
                _static[i] = crackle;
                frame.Set(i, boltColour * (_bolt[i] * boltLevel + crackle * (0.5f + 0.5f * charge)));
            }
            _sparks.Draw(frame);
        }

        /// <summary>Works out a new bolt from the top of the tree down to <paramref name="target"/>.</summary>
        private void Strike(Vector3 target, float power)
        {
            Array.Clear(_bolt);
            _steps = 0;

            // Start from a light near the top, roughly above the target
            var start = 0;
            var bestStart = float.MaxValue;
            for (var i = 0; i < tree.Count; i++)
            {
                if (tree.Height[i] < 0.85f) continue;
                var score = (tree.X[i] - target.X) * (tree.X[i] - target.X) + (tree.Y[i] - target.Y) * (tree.Y[i] - target.Y)
                            - tree.Z[i] * 0.2f + _random.NextSingle() * 0.05f;
                if (score < bestStart) { bestStart = score; start = i; }
            }

            var end = NearestLed(target);
            var path = Walk(start, end, 1f);

            // Branches forking off the main bolt, more for a bigger strike
            var branches = 2 + (int)(power * 10f);
            for (var b = 0; b < branches && path.Count > 4; b++)
            {
                var from = path[_random.Next(path.Count * 3 / 4)];
                var aimAt = tree.Coordinates[from] + new Vector3(
                    (_random.NextSingle() - 0.5f) * tree.BaseRadius * 2f,
                    (_random.NextSingle() - 0.5f) * tree.BaseRadius * 2f,
                    -tree.ZMax * (0.1f + 0.3f * _random.NextSingle()));
                Walk(from, NearestLed(aimAt), 0.6f, maxSteps: 6 + (int)(power * 14f));
            }

            // A big strike is a thicker bolt: its neighbours light too
            if (power > 0.5f)
            {
                foreach (var i in path)
                {
                    foreach (var j in tree.Neighbours[i].Take(3)) _bolt[j] = MathF.Max(_bolt[j], 0.6f * power);
                }
            }
        }

        /// <summary>Lights a jagged path of lights from <paramref name="from"/> towards <paramref name="to"/>.</summary>
        private List<int> Walk(int from, int to, float strength, int maxSteps = 400)
        {
            var path = new List<int>();
            var neighbours = tree.Neighbours;
            var target = tree.Coordinates[to];
            var led = from;
            var visited = new HashSet<int>();
            for (var n = 0; n < maxSteps && _steps < 3000; n++, _steps++)
            {
                path.Add(led);
                visited.Add(led);
                _bolt[led] = MathF.Max(_bolt[led], strength);
                if (led == to) break;

                var here = tree.DistanceSquared(led, target.X, target.Y, target.Z);
                // Nearby lights that get closer to the target, picking one of the best few at random so it zigzags
                var closer = neighbours[led]
                    .Where(j => !visited.Contains(j) && tree.DistanceSquared(j, target.X, target.Y, target.Z) < here)
                    .OrderBy(j => tree.DistanceSquared(j, target.X, target.Y, target.Z) + _random.NextSingle() * 0.02f)
                    .ToArray();
                if (closer.Length == 0)
                {
                    // Nothing closer nearby: jump to the nearest light that is closer (if any is reasonably near)
                    var best = -1;
                    var bestDistance = MathF.Max(0.09f, tree.BaseRadius * tree.BaseRadius * 0.3f);
                    for (var j = 0; j < tree.Count; j++)
                    {
                        if (visited.Contains(j) || tree.DistanceSquared(j, target.X, target.Y, target.Z) >= here) continue;
                        var d = tree.DistanceSquared(j, tree.X[led], tree.Y[led], tree.Z[led]);
                        if (d < bestDistance) { bestDistance = d; best = j; }
                    }
                    if (best < 0) break;
                    led = best;
                }
                else
                {
                    led = closer[_random.Next(Math.Min(3, closer.Length))];
                }
            }
            return path;
        }

        private int NearestLed(Vector3 p)
        {
            var best = 0;
            var bestDistance = float.MaxValue;
            for (var i = 0; i < tree.Count; i++)
            {
                var d = tree.DistanceSquared(i, p.X, p.Y, p.Z);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }
    }
}
