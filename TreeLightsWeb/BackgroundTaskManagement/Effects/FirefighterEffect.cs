using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The tree is on fire, and the phone is a fire hose: point it at the tree and hold the on-screen button to spray water.
    /// Flames go out where the water hits, with a puff of white steam, leaving the lights dark and dripping; then the fire
    /// creeps back in from the flames still burning nearby. Put the whole tree out and it pulses softly in celebration before
    /// bursting back into flames for another go.
    /// With no phone connected it sweeps the hose over the tree by itself.
    /// Its colours: "Heart of the fire", "Flames" and "Flame tips" (as for Fire), "Water" (the spray, and the drips
    /// on put-out lights) and "Steam".
    /// </summary>
    public sealed class FirefighterEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private const float TipsHeat = 0.42f, FlamesHeat = 0.9f;
        private const float DouseRate = 22f;         // how quickly water puts a light out (per second)
        private const float ReigniteRate = 0.12f;    // how quickly fire spreads back from burning neighbours (per second)
        private const float SelfReignite = 0.008f;   // ...and comes back on its own
        private const float CelebrateSeconds = 3f;

        private readonly PhoneTrigger _trigger = new(tree, motion, orientation, flickFires: false);
        private readonly float[] _doused = new float[tree.Count];   // 0 burning freely, 1 fully put out
        private readonly float[] _steam = new float[tree.Count];
        private readonly float[] _burning = new float[tree.Count];  // how much each light is burning, last frame
        private readonly float _hoseRadius = MathF.Max(0.14f, tree.BaseRadius * 0.45f);
        private readonly Random _random = new();
        private readonly SparkSystem _steamPuffs = new(tree, maxSparks: 500) { SparkRadius = MathF.Max(0.1f, tree.BaseRadius * 0.28f) };

        private Vector3 _dir;
        private bool _hasDirection;
        private float _celebrateStart = float.NegativeInfinity;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            _ = tree.Neighbours;
            _trigger.Update(t, dt, demoAim: DemoAim, demoDown: time => Fract(time / 5f) < 0.8f);
            var spraying = _trigger.Down;
            var hand = _trigger.Control.Hand;

            var target = _trigger.Direction;
            _dir = _hasDirection ? Vector3.Normalize(Vector3.Lerp(_dir, target, 1f - MathF.Exp(-dt * 18f))) : target;
            _hasDirection = true;

            Rgb heart = colours["Heart of the fire"], flames = colours["Flames"], tips = colours["Flame tips"];
            Rgb water = colours["Water"], steamColour = colours["Steam"];

            var celebrating = t - _celebrateStart < CelebrateSeconds;
            if (celebrating && t - _celebrateStart > CelebrateSeconds - dt * 1.5f)
            {
                // Back to a full blaze for another go
                Array.Clear(_doused);
            }

            var steamDecay = MathF.Exp(-dt * 2.5f);
            var douse = 1f - MathF.Exp(-dt * DouseRate);
            var totalBurning = 0f;
            var neighbours = tree.Neighbours;

            for (var i = 0; i < tree.Count; i++)
            {
                // Water hits lights near the line the hose is pointing along (only in front of it)
                var rx = tree.X[i] - hand.X;
                var ry = tree.Y[i] - hand.Y;
                var rz = tree.Z[i] - hand.Z;
                var along = MathF.Max(0f, rx * _dir.X + ry * _dir.Y + rz * _dir.Z);
                var px = rx - _dir.X * along;
                var py = ry - _dir.Y * along;
                var pz = rz - _dir.Z * along;
                var distance = MathF.Sqrt(px * px + py * py + pz * pz);
                var hit = spraying && !celebrating ? 1f - SmoothStep(_hoseRadius * 0.6f, _hoseRadius, distance) : 0f;

                var doused = _doused[i];
                var steam = _steam[i] * steamDecay;
                if (hit > 0f)
                {
                    // Putting out flames that were burning makes steam
                    var before = doused;
                    doused += (1f - doused) * douse * hit;
                    var putOut = (doused - before) * _burning[i];
                    steam = MathF.Min(1f, steam + putOut * 3f);
                    // Puffs of steam rising off it
                    if (_random.NextSingle() < putOut * 6f) Puff(i, steamColour);
                }
                else if (!celebrating)
                {
                    // Fire creeps back from burning neighbours
                    var nearby = 0f;
                    foreach (var j in neighbours[i]) nearby += _burning[j];
                    nearby /= neighbours[i].Length == 0 ? 1 : neighbours[i].Length;
                    // (only once most of the light's neighbours are burning strongly does it catch quickly)
                    doused -= dt * (SelfReignite + ReigniteRate * nearby * nearby * nearby * 3f);
                    if (doused < 0f) doused = 0f;
                }
                _doused[i] = doused;
                _steam[i] = steam;

                // The fire, as in Fire but reaching right up the tree, held down by however put out the light is
                var heat = 1.2f - tree.Height[i] * 0.95f + (Fbm(tree.X[i] * 2.2f, tree.Y[i] * 2.2f, tree.Z[i] * 1.7f - t * 1.9f) - 0.5f) * 1.3f;
                var k = Clamp01(heat) * (1f - SmoothStep(0.15f, 0.7f, doused));
                if (k < 0.12f && doused < 0.5f) k = 0.12f + 0.05f * Fbm(tree.X[i] * 4f, tree.Y[i] * 4f, t * 3f); // embers glow everywhere
                _burning[i] = k;
                totalBurning += k;

                var colour = k < TipsHeat ? tips * (k / TipsHeat)
                           : k < FlamesHeat ? Rgb.Lerp(tips, flames, (k - TipsHeat) / (FlamesHeat - TipsHeat))
                           : Rgb.Lerp(flames, heart, (k - FlamesHeat) / (1 - FlamesHeat));

                // Put-out lights drip with water, twinkling
                if (doused > 0.5f && _random.NextSingle() < dt * 1.5f) steam = MathF.Max(steam, 0.18f);
                colour += water * (doused * 0.08f);
                // The spray itself
                if (hit > 0f) colour = Rgb.Lerp(colour, water, hit * 0.55f);
                if (steam > 0.01f) colour = Rgb.Lerp(colour, steamColour, MathF.Min(1f, steam));

                if (celebrating)
                {
                    // Two soft pulses of water colour
                    var age = t - _celebrateStart;
                    colour = water * (0.5f * MathF.Pow(MathF.Sin(age / CelebrateSeconds * 2f * MathF.PI), 2f));
                }

                frame.Set(i, colour);
            }

            _steamPuffs.Simulate(dt);
            _steamPuffs.Draw(frame);

            if (!celebrating && totalBurning < tree.Count * 0.02f)
            {
                _celebrateStart = t;
            }
        }

        /// <summary>A puff of steam rising from light <paramref name="i"/>.</summary>
        private void Puff(int i, Rgb colour)
        {
            _steamPuffs.Add(new SparkSystem.Spark
            {
                Position = tree.Coordinates[i],
                Velocity = new System.Numerics.Vector3((_random.NextSingle() - 0.5f) * 0.3f, (_random.NextSingle() - 0.5f) * 0.3f, 0.5f + 0.4f * _random.NextSingle()),
                Gravity = -0.3f,
                Drag = 1.2f,
                Life = 0.8f + 0.6f * _random.NextSingle(),
                Colour = colour,
            });
        }

        /// <summary>For the demo: sweep the hose from side to side, working up the tree and back down.</summary>
        private Vector3 DemoAim(float t)
        {
            var control = _trigger.Control;
            var yaw = MathF.Sin(t * 2.1f) * 0.2f;
            var pitch = -0.3f + 0.85f * (0.5f - 0.5f * MathF.Cos(t * 0.35f));
            return Vector3.Normalize(-control.Towards + control.Right * MathF.Tan(yaw) + Vector3.UnitZ * MathF.Tan(pitch));
        }
    }
}
