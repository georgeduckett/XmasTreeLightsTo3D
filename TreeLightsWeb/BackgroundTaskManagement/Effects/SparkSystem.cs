using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Sparks (falling and slowing as they burn out) and shockwaves (shells of light growing from a point), for the phone
    /// effects that blow things up. Drawn by adding light, so they can go on top of anything.
    /// </summary>
    public sealed class SparkSystem
    {
        public sealed class Spark
        {
            public Vector3 Position, Velocity;
            public float Age, Life;
            public Rgb Colour;
            /// <summary>Twinkles as it goes, rather than glowing steadily.</summary>
            public bool Glitter;
            public float Gravity = 0.7f, Drag = 2.4f;
            /// <summary>What it fades to as it burns out (null: it just fades).</summary>
            public Rgb? FadeTo;
        }

        private sealed class Shockwave
        {
            public Vector3 Centre;
            public float Age, Speed, Life;
            public Rgb Colour;
        }

        private readonly TreeGeometry _tree;
        private readonly int _maxSparks;
        private readonly List<Spark> _sparks = [];
        private readonly List<Shockwave> _waves = [];

        public SparkSystem(TreeGeometry tree, int maxSparks = 900)
        {
            _tree = tree;
            _maxSparks = maxSparks;
            SparkRadius = MathF.Max(0.08f, tree.BaseRadius * 0.2f);
        }

        public Random Random { get; } = new();

        /// <summary>How far round each spark lights.</summary>
        public float SparkRadius { get; set; }

        public int Count => _sparks.Count;

        public bool IsEmpty => _sparks.Count == 0 && _waves.Count == 0;

        public void Add(Spark spark)
        {
            if (_sparks.Count < _maxSparks) _sparks.Add(spark);
        }

        /// <summary>
        /// A burst of sparks flying out from <paramref name="at"/> in every direction, with a shockwave: about 50 sparks at
        /// <paramref name="power"/> 0 up to 370 at 1, flying further and lasting longer the more powerful it is. A fifth of
        /// them are <paramref name="glitter"/> (if given).
        /// </summary>
        public void Burst(Vector3 at, Rgb colour, Rgb? glitter, float power, float speedScale = 1f)
        {
            var count = (int)(50 + 320 * power);
            var speed = (0.6f + 1.4f * power) * speedScale;
            for (var k = 0; k < count; k++)
            {
                var isGlitter = glitter != null && Random.NextSingle() < 0.2f;
                Add(new Spark
                {
                    Position = at,
                    Velocity = RandomUnit() * speed * (0.55f + 0.45f * Random.NextSingle()),
                    Life = 0.9f + 1.4f * power * (0.6f + 0.4f * Random.NextSingle()),
                    Colour = isGlitter ? glitter!.Value : Rgb.Lerp(colour, Rgb.White, 0.15f * Random.NextSingle()),
                    Glitter = isGlitter,
                });
            }
            Wave(at, Rgb.Lerp(colour, Rgb.White, 0.35f), power, speedScale);
        }

        /// <summary>A shell of light growing out from <paramref name="at"/>.</summary>
        public void Wave(Vector3 at, Rgb colour, float power, float speedScale = 1f) =>
            _waves.Add(new Shockwave
            {
                Centre = at,
                Speed = (1.2f + 1.8f * power) * speedScale,
                Life = 0.35f + 0.35f * power,
                Colour = colour,
            });

        public void Simulate(float dt)
        {
            for (var k = _sparks.Count - 1; k >= 0; k--)
            {
                var s = _sparks[k];
                s.Age += dt;
                if (s.Age >= s.Life)
                {
                    _sparks.RemoveAt(k);
                    continue;
                }
                s.Velocity = s.Velocity * MathF.Exp(-dt * s.Drag) - new Vector3(0, 0, s.Gravity * dt);
                s.Position += s.Velocity * dt;
            }

            for (var k = _waves.Count - 1; k >= 0; k--)
            {
                _waves[k].Age += dt;
                if (_waves[k].Age >= _waves[k].Life) _waves.RemoveAt(k);
            }
        }

        /// <summary>Adds the sparks' and shockwaves' light to <paramref name="frame"/>.</summary>
        public void Draw(ColourBuffer frame)
        {
            var tree = _tree;
            var sparkRadiusSq = SparkRadius * SparkRadius;
            foreach (var s in _sparks)
            {
                var fade = 1f - s.Age / s.Life;
                var brightness = fade * (0.6f + 0.4f * fade);
                if (s.Glitter)
                {
                    brightness *= 0.35f + 0.65f * Fract(MathF.Sin((s.Position.X + s.Age * 13f) * 91.7f) * 43758.5f);
                }
                if (brightness < 0.01f) continue;
                var colour = s.FadeTo is Rgb to ? Rgb.Lerp(to, s.Colour, fade) : s.Colour;

                for (var i = 0; i < tree.Count; i++)
                {
                    var dSq = tree.DistanceSquared(i, s.Position.X, s.Position.Y, s.Position.Z);
                    if (dSq >= sparkRadiusSq) continue;
                    frame.Add(i, colour, (1f - dSq / sparkRadiusSq) * brightness * 0.8f);
                }
            }

            foreach (var w in _waves)
            {
                var radius = w.Age * w.Speed;
                var thickness = SparkRadius * 1.3f;
                var fade = 1f - w.Age / w.Life;
                for (var i = 0; i < tree.Count; i++)
                {
                    var d = MathF.Sqrt(tree.DistanceSquared(i, w.Centre.X, w.Centre.Y, w.Centre.Z));
                    var shell = 1f - MathF.Abs(d - radius) / thickness;
                    if (shell > 0f) frame.Add(i, w.Colour, shell * fade * 0.9f);
                }
            }
        }

        public Vector3 RandomUnit()
        {
            var z = Random.NextSingle() * 2f - 1f;
            var angle = Random.NextSingle() * Tau;
            var r = MathF.Sqrt(1f - z * z);
            return new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), z);
        }

        public Vector3 RandomInBall(float radius) => RandomUnit() * radius * MathF.Cbrt(Random.NextSingle());

        /// <summary>Adds a glowing ball of light at <paramref name="centre"/> to <paramref name="frame"/>.</summary>
        public static void Glow(TreeGeometry tree, ColourBuffer frame, Vector3 centre, float radius, Rgb colour, float brightness)
        {
            var radiusSq = radius * radius;
            for (var i = 0; i < tree.Count; i++)
            {
                var dSq = tree.DistanceSquared(i, centre.X, centre.Y, centre.Z);
                if (dSq >= radiusSq) continue;
                frame.Add(i, colour, (1f - MathF.Sqrt(dSq) / radius) * brightness);
            }
        }
    }
}
