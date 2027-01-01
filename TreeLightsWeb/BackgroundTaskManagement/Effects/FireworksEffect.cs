using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Fireworks: rockets with a trail (straight or spiralling) climb from the base to burst in the upper half of the
    /// tree into varied displays (peonies, double shells, glitter, rings, crossed rings, willows, rainbows, palms,
    /// crossettes and crackle). Each firework finishes completely before the next one launches.
    /// Its colours: "Rocket" (the rocket climbing), "Bursts" (the palette's colours, a different one for each firework, or
    /// the one colour they've been given), "Gold" (the gold glitter and willows, and the crackle's pops, which are paler)
    /// and "Embers" (the rockets' trails, and what sparks fade to as they burn out).
    /// <para>
    /// The festive version (the New Year countdown's) also has shaped bursts facing the front of the tree (hearts and
    /// stars), Saturns (a ball with a ring round it) and multi-breaks (bursts going off one after another in the same
    /// place, each a different colour), and its balls of sparks come in colour patterns: two-tone (a core of one colour
    /// inside another), halves, stripes, confetti (every spark a different colour) and colour-changing. Its bursts take
    /// their colours from the palette it's given rather than the one in use.
    /// </para>
    /// </summary>
    /// <param name="festivePalette">The festive version's colours (null for the ordinary Fireworks).</param>
    /// <param name="front">Which side faces the room (the festive version's shaped bursts face it).</param>
    public sealed class FireworksEffect(TreeGeometry tree, AnimationColours colours, PaletteSampler? festivePalette = null,
                                        TreeOrientation? front = null) : ITreeEffect
    {
        private const float RocketGravity = 2.2f;   // tree units/s² (the tree is about 2 wide)
        private const float SparkGravity = 0.9f;
        private const float SparkDrag = 1.6f;       // per second
        // A crackling star ends with a pop: one quick, small flash (pale gold) where it is, and then it's gone
        private const float PopSeconds = 0.09f;

        private enum BurstKind
        {
            Peony,
            DoubleShell,
            GoldGlitter,
            Ring,
            CrossedRings,
            Willow,
            Rainbow,
            Palm,
            Crossette,
            Crackle,
            // Only in the festive version
            Saturn,
            Heart,
            Star,
            MultiBreak,
        }

        private static readonly BurstKind[] FestiveOnly = [BurstKind.Saturn, BurstKind.Heart, BurstKind.Star, BurstKind.MultiBreak];

        /// <summary>How the festive version colours a ball of sparks.</summary>
        private enum ColourPattern
        {
            Solid,
            TwoTone,
            Halves,
            Stripes,
            Confetti,
            ColourChange,
        }

        private bool Festive => festivePalette != null;

        // The tree seen from the front, for the shapes: a shape drawn in 3D would only light the LEDs where its plane cuts
        // the tree's surface (two lines down the sides), so shapes are drawn on the front of the tree, like text
        private readonly FrontView? _view = festivePalette == null ? null : new FrontView(tree, front ?? new TreeOrientation(0, false));

        private sealed class Rocket
        {
            public float X, Y, Z, AnchorX, AnchorY, Vx, Vy, Vz;
            public float SpiralRadius, SpiralSpeed, SpiralPhase;
            public BurstKind Kind;
            public readonly List<(float X, float Y, float Z, float T)> Trail = [];
        }

        private sealed class SubShell
        {
            public float X, Y, Z, Vx, Vy, Vz, Age, Fuse;
            public Rgb Colour;
            public readonly List<(float X, float Y, float Z, float T)> Trail = [];
        }

        private sealed class Spark
        {
            public float X, Y, Z, Vx, Vy, Vz, Age, Life;
            public float Drag = SparkDrag;
            public float Gravity = SparkGravity;
            public Rgb Colour;
            public bool Glitter;
            public bool LongTrail;
            public float PopAt = float.PositiveInfinity; // when a crackling star pops (its age)
            public bool Flat;                            // a shape's star: X is across the front view (u), and Y isn't used
            public Rgb? ChangeTo;                        // a colour-changing star's second colour
            public float ChangeAt = 0.45f;               // when it changes (as a fraction of its life)
        }

        /// <summary>A burst still to go off (a multi-break's later ones), where and when.</summary>
        private sealed record PendingBurst(float X, float Y, float Z, float At, Rgb Colour, float Speed, int Count);

        private readonly List<Rocket> _rockets = [];
        private readonly List<SubShell> _subShells = [];
        private readonly List<Spark> _sparks = [];
        private readonly List<(float X, float Y, float Z, float Start)> _pops = [];
        private readonly List<PendingBurst> _pending = [];
        private readonly Queue<BurstKind> _burstOrder = new();
        private readonly Queue<ColourPattern> _patternOrder = new();
        private float _now;
        private readonly Random _random = new();
        private BurstKind _lastBurstKind;
        private float _nextLaunch = 0.2f;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            _now = t;
            var finished = _rockets.Count == 0 && _subShells.Count == 0 && _sparks.Count == 0 && _pops.Count == 0 && _pending.Count == 0;
            if (finished)
            {
                if (float.IsPositiveInfinity(_nextLaunch))
                {
                    _nextLaunch = t + 0.2f;
                }
                else if (t >= _nextLaunch)
                {
                    _rockets.Add(CreateRocket());
                    _nextLaunch = float.PositiveInfinity;
                }
            }

            for (var r = _rockets.Count - 1; r >= 0; r--)
            {
                var rocket = _rockets[r];
                rocket.AnchorX += rocket.Vx * dt;
                rocket.AnchorY += rocket.Vy * dt;
                rocket.Z += rocket.Vz * dt;
                rocket.Vz -= RocketGravity * dt;
                if (rocket.SpiralRadius > 0)
                {
                    rocket.SpiralPhase += rocket.SpiralSpeed * dt;
                    var taper = MathF.Max(0.25f, 1 - 0.6f * (rocket.Z / tree.ZMax));
                    rocket.X = rocket.AnchorX + rocket.SpiralRadius * taper * MathF.Cos(rocket.SpiralPhase);
                    rocket.Y = rocket.AnchorY + rocket.SpiralRadius * taper * MathF.Sin(rocket.SpiralPhase);
                }
                else
                {
                    rocket.X = rocket.AnchorX;
                    rocket.Y = rocket.AnchorY;
                }

                var trailLife = rocket.SpiralRadius > 0 ? 0.35f : 0.25f;
                rocket.Trail.Add((rocket.X, rocket.Y, rocket.Z, t));
                rocket.Trail.RemoveAll(p => t - p.T > trailLife);
                if (rocket.Vz <= 0)
                {
                    Burst(rocket);
                    _rockets.RemoveAt(r);
                }
            }

            for (var b = _subShells.Count - 1; b >= 0; b--)
            {
                var sub = _subShells[b];
                sub.X += sub.Vx * dt;
                sub.Y += sub.Vy * dt;
                sub.Z += sub.Vz * dt;
                sub.Vz -= SparkGravity * dt;
                sub.Age += dt;
                sub.Trail.Add((sub.X, sub.Y, sub.Z, t));
                sub.Trail.RemoveAll(p => t - p.T > 0.2f);
                if (sub.Age >= sub.Fuse)
                {
                    AddSphere(sub.X, sub.Y, sub.Z, 16, 0.55f, 0.85f, 1.0f, 1.35f, _ => sub.Colour);
                    _subShells.RemoveAt(b);
                }
            }

            for (var p = _pending.Count - 1; p >= 0; p--)
            {
                var pending = _pending[p];
                if (t < pending.At) continue;
                AddSphere(pending.X, pending.Y, pending.Z, pending.Count, pending.Speed * 0.85f, pending.Speed * 1.15f, 1.3f, 1.8f, _ => pending.Colour);
                _pending.RemoveAt(p);
            }

            for (var s = _sparks.Count - 1; s >= 0; s--)
            {
                var spark = _sparks[s];
                var drag = MathF.Exp(-spark.Drag * dt);
                spark.Vx *= drag;
                spark.Vy *= drag;
                spark.Vz = spark.Vz * drag - spark.Gravity * dt;
                spark.X += spark.Vx * dt;
                spark.Y += spark.Vy * dt;
                spark.Z += spark.Vz * dt;
                spark.Age += dt;
                if (spark.Age >= spark.PopAt)
                {
                    // A crackling star burns out with a pop
                    _pops.Add((spark.X, spark.Y, spark.Z, t));
                    _sparks.RemoveAt(s);
                }
                else if (spark.Age >= spark.Life)
                {
                    _sparks.RemoveAt(s);
                }
            }
            _pops.RemoveAll(p => t - p.Start >= PopSeconds); // (each is shown at least once, however long the frames)

            // (A burst doesn't light the whole tree faintly: the LEDs can't show light that dim, and with the dimmest level set
            // it would show as every LED blinking on and off)
            frame.Clear();

            // (Read each frame, so a change on the Configuration page shows straight away)
            var rocketColour = colours["Rocket"];
            var embers = colours["Embers"];
            var popColour = Rgb.Lerp(colours["Gold"], Rgb.White, 0.5f);

            foreach (var rocket in _rockets)
            {
                var trailLife = rocket.SpiralRadius > 0 ? 0.35f : 0.25f;
                var trailPeak = rocket.SpiralRadius > 0 ? 0.75f : 0.5f;
                Glow(frame, rocket.X, rocket.Y, rocket.Z, rocketColour, 1, 0.006f);
                foreach (var p in rocket.Trail)
                {
                    var fade = 1 - (t - p.T) / trailLife;
                    Glow(frame, p.X, p.Y, p.Z, embers, trailPeak * fade * fade, 0.004f);
                }
            }

            foreach (var sub in _subShells)
            {
                Glow(frame, sub.X, sub.Y, sub.Z, sub.Colour, 1, 0.008f);
                foreach (var p in sub.Trail)
                {
                    var fade = 1 - (t - p.T) / 0.2f;
                    Glow(frame, p.X, p.Y, p.Z, sub.Colour, 0.5f * fade * fade, 0.005f);
                }
            }

            foreach (var spark in _sparks)
            {
                var age = spark.Age / spark.Life;
                var starColour = spark.ChangeTo is { } changeTo
                    ? Rgb.Lerp(spark.Colour, changeTo, Clamp01((age - spark.ChangeAt) / 0.12f))
                    : spark.Colour;
                var colour = age < 0.08f ? Rgb.Lerp(Rgb.White, starColour, age / 0.08f)
                           : age > 0.7f ? Rgb.Lerp(starColour, embers, (age - 0.7f) / 0.3f)
                           : starColour;
                var brightness = MathF.Pow(1 - age, 1.2f);
                if (spark.Glitter) brightness *= 0.3f + 0.7f * _random.NextSingle();
                if (spark.Flat)
                {
                    GlowOnFront(frame, spark.X, spark.Z, colour, brightness, 0.006f);
                    GlowOnFront(frame, spark.X - spark.Vx * 0.05f, spark.Z - spark.Vz * 0.05f, colour, brightness * 0.5f, 0.005f);
                    continue;
                }
                Glow(frame, spark.X, spark.Y, spark.Z, colour, brightness, 0.01f);
                // A streak behind it, along the way it's moving
                var steps = spark.LongTrail ? 4 : 2;
                for (var k = 1; k <= steps; k++)
                {
                    var back = k * 0.05f;
                    Glow(frame, spark.X - spark.Vx * back, spark.Y - spark.Vy * back, spark.Z - spark.Vz * back, colour, brightness * (0.55f / k), 0.008f);
                }
            }

            // Crackling stars' pops: each pops once, fading quickly, and lights just the LEDs where it is (stars flashing white
            // on and off at random instead look like lots of LEDs flickering)
            foreach (var (x, y, z, start) in _pops)
            {
                var fade = 1 - (t - start) / PopSeconds;
                Glow(frame, x, y, z, popColour, fade * fade, 0.004f);
            }
        }

        private BurstKind NextBurstKind()
        {
            if (_burstOrder.Count == 0)
            {
                var kinds = Enum.GetValues<BurstKind>().Where(k => Festive || !FestiveOnly.Contains(k)).OrderBy(_ => _random.Next()).ToList();
                if (kinds.Count > 1 && kinds[0] == _lastBurstKind)
                {
                    (kinds[0], kinds[^1]) = (kinds[^1], kinds[0]);
                }
                foreach (var k in kinds) _burstOrder.Enqueue(k);
            }
            return _lastBurstKind = _burstOrder.Dequeue();
        }

        private Rocket CreateRocket()
        {
            var kind = NextBurstKind();
            var spiral = _random.Next(3) == 0;
            var angle = _random.NextSingle() * Tau;
            var radius = MathF.Sqrt(_random.NextSingle()) * tree.ConeRadius(0) * (spiral ? 0.18f : kind is BurstKind.Heart or BurstKind.Star ? 0.1f : 0.5f);
            var minFraction = kind switch
            {
                BurstKind.Willow => 0.62f,
                BurstKind.Crossette => 0.55f,
                // Shapes go off in the middle of the tree, where there's room for them to be seen
                BurstKind.Heart or BurstKind.Star => 0.5f,
                _ => 0.52f,
            };
            var maxFraction = kind is BurstKind.Heart or BurstKind.Star ? 0.62f : 0.86f;
            var burstHeight = (minFraction + _random.NextSingle() * (maxFraction - minFraction)) * tree.ZMax;
            var anchorX = radius * MathF.Cos(angle);
            var anchorY = radius * MathF.Sin(angle);
            var vz = MathF.Sqrt(2 * RocketGravity * burstHeight);
            var flightTime = vz / RocketGravity;
            var drift = spiral ? 1f : 0.5f;
            var spiralRadius = spiral ? 0.22f : 0f;
            var spiralPhase = _random.NextSingle() * Tau;

            return new Rocket
            {
                AnchorX = anchorX,
                AnchorY = anchorY,
                X = anchorX + spiralRadius * MathF.Cos(spiralPhase),
                Y = anchorY + spiralRadius * MathF.Sin(spiralPhase),
                Z = 0,
                // Drift towards the middle so the burst is inside the tree
                Vx = -anchorX * drift / flightTime,
                Vy = -anchorY * drift / flightTime,
                Vz = vz,
                SpiralRadius = spiralRadius,
                SpiralSpeed = (_random.Next(2) == 0 ? 1 : -1) * (12f + _random.NextSingle() * 4f),
                SpiralPhase = spiralPhase,
                Kind = kind,
            };
        }

        private void Burst(Rocket rocket)
        {
            // The bursts' colours: the palette's, or the one colour they've been given
            var burstColours = festivePalette ?? (colours.Own("Bursts") is { } own ? new PaletteSampler([own], 0) : colours.Palette);
            var colourIndex = _random.Next(burstColours.Count);
            var main = burstColours[colourIndex];
            var second = burstColours.Count > 1 ? burstColours[colourIndex + 1] : Rgb.Lerp(main, Rgb.White, 0.7f);
            var gold = colours["Gold"];
            var count = 60 + _random.Next(25);
            var third = burstColours.Count > 2 ? burstColours[colourIndex + 2] : Rgb.White;
            var first = _sparks.Count; // (the festive version colours the sparks added, below, in a pattern)
            var patterned = rocket.Kind is BurstKind.Peony or BurstKind.DoubleShell or BurstKind.Crackle;

            switch (rocket.Kind)
            {
                case BurstKind.Peony:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, count, 0.9f, 1.3f, 1.4f, 2.0f, _ => main);
                    break;

                case BurstKind.DoubleShell:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, 28, 0.45f, 0.65f, 1.2f, 1.6f, _ => second);
                    AddSphere(rocket.X, rocket.Y, rocket.Z, 55, 1.05f, 1.35f, 1.5f, 2.0f, _ => main);
                    break;

                case BurstKind.GoldGlitter:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, count, 0.85f, 1.25f, 1.6f, 2.2f, _ => gold, glitter: true);
                    break;

                case BurstKind.Ring:
                {
                    var (_, b, c) = RandomBasis();
                    AddRing(rocket.X, rocket.Y, rocket.Z, b, c, 56, 1.15f, 1.5f, 1.9f, main);
                    break;
                }

                case BurstKind.CrossedRings:
                {
                    var (a, b, c) = RandomBasis();
                    AddRing(rocket.X, rocket.Y, rocket.Z, b, c, 34, 1.15f, 1.5f, 1.9f, main);
                    AddRing(rocket.X, rocket.Y, rocket.Z, a, b, 34, 1.15f, 1.5f, 1.9f, second);
                    break;
                }

                case BurstKind.Willow:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, 60, 0.5f, 0.85f, 2.0f, 2.5f, _ => Rgb.Lerp(gold, Rgb.White, 0.3f),
                              longTrail: true, drag: 1.15f, gravity: 1.05f);
                    break;

                case BurstKind.Rainbow:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, count, 0.95f, 1.35f, 1.5f, 2.0f,
                              n => burstColours.Sample(n / (float)count), longTrail: true);
                    break;

                case BurstKind.Palm:
                {
                    var arms = 9 + _random.Next(3);
                    var baseAngle = _random.NextSingle() * Tau;
                    ReadOnlySpan<float> tiers = [0.82f, 0.96f, 1.10f, 1.22f, 1.34f];
                    for (var arm = 0; arm < arms; arm++)
                    {
                        var a = baseAngle + arm * Tau / arms + (_random.NextSingle() - 0.5f) * 0.2f;
                        var z = 0.15f + _random.NextSingle() * 0.65f;
                        var r = MathF.Sqrt(1 - z * z);
                        float dx = r * MathF.Cos(a), dy = r * MathF.Sin(a);
                        foreach (var tier in tiers)
                        {
                            var speed = tier + (_random.NextSingle() - 0.5f) * 0.04f;
                            _sparks.Add(new Spark
                            {
                                X = rocket.X, Y = rocket.Y, Z = rocket.Z,
                                Vx = dx * speed, Vy = dy * speed, Vz = z * speed,
                                Life = 1.55f + _random.NextSingle() * 0.4f,
                                Colour = main,
                                LongTrail = true,
                            });
                        }
                    }
                    break;
                }

                case BurstKind.Crossette:
                {
                    var arms = 5;
                    var baseAngle = _random.NextSingle() * Tau;
                    for (var k = 0; k < arms; k++)
                    {
                        var a = baseAngle + k * Tau / arms + (_random.NextSingle() - 0.5f) * 0.25f;
                        var hSpeed = 0.65f + _random.NextSingle() * 0.2f;
                        _subShells.Add(new SubShell
                        {
                            X = rocket.X, Y = rocket.Y, Z = rocket.Z,
                            Vx = hSpeed * MathF.Cos(a),
                            Vy = hSpeed * MathF.Sin(a),
                            Vz = 0.45f + _random.NextSingle() * 0.3f,
                            Fuse = 0.32f + _random.NextSingle() * 0.08f,
                            Colour = burstColours[colourIndex + k],
                        });
                    }
                    break;
                }

                case BurstKind.Crackle:
                    AddSphere(rocket.X, rocket.Y, rocket.Z, count, 0.9f, 1.25f, 1.5f, 2.0f, _ => main, crackle: true);
                    break;

                case BurstKind.Saturn:
                {
                    AddSphere(rocket.X, rocket.Y, rocket.Z, 40, 0.45f, 0.7f, 1.4f, 1.8f, _ => main);
                    // A ring tilted a little, so it's seen as a ring rather than edge on
                    var (_, b, c) = RandomBasis();
                    var tilt = Normalise((b.X * 0.3f, b.Y * 0.3f, 1f));
                    var across = Normalise(Cross(tilt, (1, 0, 0)));
                    var other = Cross(tilt, across);
                    AddRing(rocket.X, rocket.Y, rocket.Z, across, other, 48, 1.3f, 1.6f, 2.0f, second);
                    break;
                }

                case BurstKind.Heart:
                    AddShape(rocket, 46, a =>
                    {
                        var sin = MathF.Sin(a);
                        return (16 * sin * sin * sin / 17, (13 * MathF.Cos(a) - 5 * MathF.Cos(2 * a) - 2 * MathF.Cos(3 * a) - MathF.Cos(4 * a)) / 17 + 0.15f);
                    }, _random.Next(2) == 0 ? new Rgb(1f, 0.08f, 0.25f) : new Rgb(1f, 0.3f, 0.65f)); // red or pink
                    break;

                case BurstKind.Star:
                    AddShape(rocket, 50, a =>
                    {
                        // Round a five-pointed star's outline: out to a point and back in to the notch between points
                        var sector = Tau / 5;
                        var f = Fract(a / sector);
                        var corner = (int)MathF.Floor(a / sector);
                        float outer = 1f, inner = 0.42f;
                        var a0 = corner * sector + MathF.PI / 2;
                        float x0 = outer * MathF.Cos(a0), y0 = outer * MathF.Sin(a0);
                        float xm = inner * MathF.Cos(a0 + sector / 2), ym = inner * MathF.Sin(a0 + sector / 2);
                        float x1 = outer * MathF.Cos(a0 + sector), y1 = outer * MathF.Sin(a0 + sector);
                        return f < 0.5f ? (x0 + (xm - x0) * f * 2, y0 + (ym - y0) * f * 2) : (xm + (x1 - xm) * (f - 0.5f) * 2, ym + (y1 - ym) * (f - 0.5f) * 2);
                    }, _random.Next(2) == 0 ? gold : main);
                    break;

                case BurstKind.MultiBreak:
                {
                    AddSphere(rocket.X, rocket.Y, rocket.Z, 36, 0.5f, 0.7f, 1.2f, 1.6f, _ => main);
                    _pending.Add(new PendingBurst(rocket.X, rocket.Y, rocket.Z - 0.05f, _now + 0.5f, second, 0.9f, 40));
                    _pending.Add(new PendingBurst(rocket.X, rocket.Y, rocket.Z - 0.1f, _now + 1.0f, third, 1.25f, 48));
                    break;
                }
            }

            if (Festive && patterned)
            {
                ApplyPattern(first, NextPattern(), main, second, third, burstColours);
            }
        }

        private ColourPattern NextPattern()
        {
            if (_patternOrder.Count == 0)
            {
                foreach (var p in Enum.GetValues<ColourPattern>().OrderBy(_ => _random.Next())) _patternOrder.Enqueue(p);
            }
            return _patternOrder.Dequeue();
        }

        /// <summary>Colours the sparks from <paramref name="first"/> on (a burst just added) in a pattern.</summary>
        private void ApplyPattern(int first, ColourPattern pattern, Rgb main, Rgb second, Rgb third, PaletteSampler palette)
        {
            var (axis, _, _) = RandomBasis();
            var fastest = 0f;
            for (var i = first; i < _sparks.Count; i++) fastest = MathF.Max(fastest, Speed(_sparks[i]));
            for (var i = first; i < _sparks.Count; i++)
            {
                var spark = _sparks[i];
                var speed = Speed(spark);
                var along = speed < 1e-4f ? 0 : (spark.Vx * axis.X + spark.Vy * axis.Y + spark.Vz * axis.Z) / speed;
                switch (pattern)
                {
                    case ColourPattern.TwoTone:
                        // The slower sparks stay nearer the middle, so they make a core of a second colour
                        spark.Colour = speed < fastest * 0.8f ? second : main;
                        break;
                    case ColourPattern.Halves:
                        spark.Colour = along < 0 ? main : second;
                        break;
                    case ColourPattern.Stripes:
                        spark.Colour = ((int)MathF.Floor((along + 1) * 2.5f) % 3) switch { 0 => main, 1 => second, _ => third };
                        break;
                    case ColourPattern.Confetti:
                        spark.Colour = palette.Random(_random);
                        break;
                    case ColourPattern.ColourChange:
                        spark.ChangeTo = second;
                        spark.ChangeAt = 0.38f + _random.NextSingle() * 0.1f;
                        break;
                }
            }
        }

        private static float Speed(Spark spark) => MathF.Sqrt(spark.Vx * spark.Vx + spark.Vy * spark.Vy + spark.Vz * spark.Vz);

        /// <summary>
        /// A burst in the shape of an outline (points round it for angles 0 to 2π, about 1 across), upright and facing the
        /// front of the tree. All its sparks slow down at the same rate and fall together, so it keeps its shape as it grows.
        /// </summary>
        private void AddShape(Rocket rocket, int count, Func<float, (float X, float Y)> outline, Rgb colour)
        {
            // Where the rocket is, across the front view
            var viewer = (-90 + (front?.FrontDirection ?? 0)) * MathF.PI / 180;
            float rightX = -MathF.Sin(viewer), rightY = MathF.Cos(viewer);
            var u0 = (rocket.X * rightX + rocket.Y * rightY) * (front?.Mirrored == true ? -1 : 1);
            const float Speed = 1.05f;
            for (var n = 0; n < count; n++)
            {
                var (u, v) = outline(n * Tau / count);
                _sparks.Add(new Spark
                {
                    X = u0, Y = 0, Z = rocket.Z,
                    Vx = u * Speed, Vy = 0, Vz = v * Speed,
                    Flat = true,
                    Life = 1.9f,
                    Colour = colour,
                    Gravity = SparkGravity * 0.5f,
                });
            }
        }

        private void AddSphere(float x, float y, float z, int count, float minSpeed, float maxSpeed, float minLife, float maxLife,
                               Func<int, Rgb> colourFor, bool glitter = false, bool crackle = false, bool longTrail = false,
                               float drag = SparkDrag, float gravity = SparkGravity)
        {
            for (var n = 0; n < count; n++)
            {
                var (dx, dy, dz) = RandomDirection();
                var speed = minSpeed + _random.NextSingle() * (maxSpeed - minSpeed);
                var life = minLife + _random.NextSingle() * (maxLife - minLife);
                _sparks.Add(new Spark
                {
                    X = x, Y = y, Z = z,
                    Vx = dx * speed, Vy = dy * speed, Vz = dz * speed,
                    Life = life,
                    Colour = colourFor(n),
                    Glitter = glitter,
                    // Crackling stars pop at different times through the second half of their life, so the burst crackles
                    PopAt = crackle ? life * (0.5f + 0.4f * _random.NextSingle()) : float.PositiveInfinity,
                    LongTrail = longTrail,
                    Drag = drag,
                    Gravity = gravity,
                });
            }
        }

        private void AddRing(float x, float y, float z, (float X, float Y, float Z) u, (float X, float Y, float Z) v,
                             int count, float speed, float minLife, float maxLife, Rgb colour)
        {
            for (var n = 0; n < count; n++)
            {
                var a = n * Tau / count;
                float ca = MathF.Cos(a), sa = MathF.Sin(a);
                _sparks.Add(new Spark
                {
                    X = x, Y = y, Z = z,
                    Vx = (u.X * ca + v.X * sa) * speed,
                    Vy = (u.Y * ca + v.Y * sa) * speed,
                    Vz = (u.Z * ca + v.Z * sa) * speed,
                    Life = minLife + _random.NextSingle() * (maxLife - minLife),
                    Colour = colour,
                });
            }
        }

        private ((float X, float Y, float Z) A, (float X, float Y, float Z) B, (float X, float Y, float Z) C) RandomBasis()
        {
            var a = RandomDirection();
            var b = Normalise(Cross(a, RandomDirection()));
            var c = Cross(a, b);
            return (a, b, c);
        }

        private void Glow(ColourBuffer frame, float x, float y, float z, Rgb colour, float brightness, float size)
        {
            if (brightness <= 0.005f) return;
            var reach = size * 5;
            for (var i = 0; i < tree.Count; i++)
            {
                var d2 = tree.DistanceSquared(i, x, y, z);
                if (d2 < reach) frame.Add(i, colour, MathF.Exp(-d2 / size) * brightness);
            }
        }

        /// <summary>A glow on the front of the tree at (u, z) in the front view (the LEDs round the sides and back stay off).</summary>
        private void GlowOnFront(ColourBuffer frame, float u, float z, Rgb colour, float brightness, float size)
        {
            if (brightness <= 0.005f || _view == null) return;
            var reach = size * 5;
            for (var i = 0; i < tree.Count; i++)
            {
                var weight = _view.Weight[i];
                if (weight <= 0) continue;
                float du = _view.U[i] - u, dz = tree.Z[i] - z;
                var d2 = du * du + dz * dz;
                if (d2 < reach) frame.Add(i, colour, MathF.Exp(-d2 / size) * brightness * weight);
            }
        }

        private (float X, float Y, float Z) RandomDirection()
        {
            var z = _random.NextSingle() * 2 - 1;
            var a = _random.NextSingle() * Tau;
            var r = MathF.Sqrt(1 - z * z);
            return (r * MathF.Cos(a), r * MathF.Sin(a), z);
        }

        private static (float X, float Y, float Z) Cross((float X, float Y, float Z) a, (float X, float Y, float Z) b) =>
            (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        private static (float X, float Y, float Z) Normalise((float X, float Y, float Z) v)
        {
            var l = MathF.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
            return l < 1e-6f ? (1, 0, 0) : (v.X / l, v.Y / l, v.Z / l);
        }
    }
}
