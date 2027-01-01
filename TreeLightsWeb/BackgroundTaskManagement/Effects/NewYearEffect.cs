using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The New Year countdown, drawn from how long it is until midnight (not from when it started, so it can start at any
    /// point and still land on midnight):
    /// <list type="bullet">
    /// <item>more than 10 minutes to go: soft gold and silver twinkles, breathing slowly;</item>
    /// <item>10 minutes to 1 minute to go: the tree fills with warm gold from the base, reaching the tip with a minute to go;</item>
    /// <item>the last minute: the tree full of gold, glowing brighter and back every few seconds;</item>
    /// <item>the last 10 seconds: big white numbers (10 down to 1) on the front, each on its second, while the gold drains
    /// from the top down;</item>
    /// <item>midnight: a white burst rolling down from the tip, then festive fireworks (see <see cref="FireworksEffect"/>: hearts, stars, Saturns, multi-breaks and colour patterns as well as its usual bursts, three displays at once to start with, then two)
    /// until <c>fireworksSeconds</c> after midnight, fading out over the last few seconds.</item>
    /// </list>
    /// The fireworks' rocket, gold and ember colours are Fireworks'; their bursts use a bright palette of their own.
    /// </summary>
    public sealed class NewYearEffect : ICompletableEffect
    {
        public const double FillSeconds = 600;    // the gold starts filling the tree 10 minutes before midnight
        public const double TickSeconds = 60;     // and is full, and ticking, for the last minute
        public const double CountSeconds = 10;    // the numbers count down the last 10 seconds
        private const float GlowSeconds = 5;      // how long each swell of the last minute's glow takes (10 of them)

        private const float WaveSeconds = 0.6f;   // how long midnight's white burst takes to roll from the tip to the base
        private const float ExtraShowSeconds = 45; // how long the third firework display runs for after midnight
        private const float FadeOutSeconds = 3;

        private static readonly Rgb Gold = new(1f, 0.6f, 0.14f);
        private static readonly Rgb Silver = new(0.72f, 0.78f, 0.9f);
        private static readonly Rgb Digits = new(1f, 1f, 1f);

        // The fireworks' colours: bright and varied (whatever the palette in use), so every burst's different
        private static readonly PaletteSampler FestivePalette = PaletteSampler.FromHex(
            ["#FF1A1A", "#FFB300", "#1AFF4A", "#2A6BFF", "#C040FF", "#00E5FF", "#FF40A0", "#FFFFFF", "#FF6A00"], 0);

        private readonly TreeGeometry _tree;
        private readonly FrontView _view;
        private readonly TreeOrientation _orientation;
        private readonly Func<double> _secondsToMidnight;
        private readonly double _fireworksSeconds;
        private readonly AnimationColours _fireworkColours;
        private readonly float[] _twinklePhase, _twinkleRate;
        private readonly bool[] _silver;
        private readonly Picture[] _numbers = new Picture[11];
        private readonly Show[] _shows;

        /// <summary>A firework display (a <see cref="FireworksEffect"/>) that starts some time after midnight.</summary>
        private sealed class Show(float startsAfter, float endsAfter, ColourBuffer frame)
        {
            public readonly float StartsAfter = startsAfter, EndsAfter = endsAfter;
            public readonly ColourBuffer Frame = frame;
            public FireworksEffect? Effect;
            public float Time;
        }

        /// <param name="secondsToMidnight">How long until midnight, in seconds (negative once it's past).</param>
        /// <param name="fireworksSeconds">How long the fireworks go on after midnight.</param>
        public NewYearEffect(TreeGeometry tree, TreeOrientation orientation, AnimationColours fireworkColours, Func<double> secondsToMidnight,
                             double fireworksSeconds)
        {
            _tree = tree;
            _view = new FrontView(tree, orientation);
            _orientation = orientation;
            _fireworkColours = fireworkColours;
            _secondsToMidnight = secondsToMidnight;
            _fireworksSeconds = Math.Max(5, fireworksSeconds);

            var random = new Random(2027);
            _twinklePhase = new float[tree.Count];
            _twinkleRate = new float[tree.Count];
            _silver = new bool[tree.Count];
            for (var i = 0; i < tree.Count; i++)
            {
                _twinklePhase[i] = (float)random.NextDouble() * Tau;
                _twinkleRate[i] = 0.5f + (float)random.NextDouble() * 1.1f;
                _silver[i] = random.NextDouble() < 0.3;
            }

            // The numbers, centred on the front, in the lower part of the tree where it's wide enough for "10"
            for (var n = 1; n <= 10; n++)
            {
                var letterHeight = tree.ZMax * (n == 10 ? 0.4f : 0.46f);
                var picture = TextPicture.Create(n.ToString(), letterHeight, baseline: tree.ZMax * 0.14f, pixelsPerUnit: 60);
                picture.Left = -picture.WidthInUnits / 2;
                _numbers[n] = picture;
            }

            var end = (float)_fireworksSeconds;
            _shows =
            [
                new(0.4f, end, new ColourBuffer(tree.Count)),
                new(1.5f, end, new ColourBuffer(tree.Count)),
                new(2.6f, MathF.Min(end, ExtraShowSeconds), new ColourBuffer(tree.Count)),
            ];
        }

        public bool IsFinished { get; private set; }

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var s = _secondsToMidnight();
            if (s > 0)
            {
                RenderCountdown(t, s, frame);
            }
            else
            {
                RenderCelebration((float)-s, dt, frame);
            }
        }

        // ---- Before midnight

        private void RenderCountdown(float t, double s, ColourBuffer frame)
        {
            // How much of the tree is gold (as a height, 0-1), and how bright the gold is
            float level, gold;
            if (s > TickSeconds)
            {
                level = (float)Math.Clamp((FillSeconds - s) / (FillSeconds - TickSeconds), 0, 1);
                gold = 0.5f;
            }
            else if (s > CountSeconds)
            {
                level = 1;
                // A slow, gentle glow: the gold swells and settles every few seconds (starting and ending settled, so it
                // follows on smoothly from the filling and into the count), a little stronger as midnight gets nearer
                var into = (float)(TickSeconds - s);
                var swell = 0.5f - 0.5f * MathF.Cos(into * Tau / GlowSeconds);
                var strength = 0.22f + 0.14f * into / (float)(TickSeconds - CountSeconds);
                gold = 0.5f + strength * swell;
            }
            else
            {
                // Draining from the top, a tenth each second, and dimmer so the numbers stand out
                level = (float)(s / CountSeconds);
                gold = 0.32f + 0.18f * Clamp01((float)(s - (CountSeconds - 1)));
            }
            // Map the level so that at 0 nothing's filled and at 1 the tip is
            var top = -0.05f + level * 1.1f;

            // The numbers: each appears on its second, then fades a little through it
            Picture? number = null;
            var numberBrightness = 0f;
            if (s <= CountSeconds)
            {
                var n = (int)Math.Ceiling(s);
                number = _numbers[Math.Clamp(n, 1, 10)];
                var sinceTick = (float)(n - s);
                numberBrightness = Clamp01(sinceTick / 0.04f) * (1 - 0.6f * sinceTick);
            }

            var breathe = 0.85f + 0.15f * MathF.Sin(t * Tau / 8);
            for (var i = 0; i < _tree.Count; i++)
            {
                var h = _tree.Height[i];
                var twinkle = MathF.Pow(0.5f + 0.5f * MathF.Sin(t * _twinkleRate[i] + _twinklePhase[i]), 4);
                var background = (_silver[i] ? Silver : Gold) * ((0.1f + 0.4f * twinkle) * breathe);

                var filled = SmoothStep(top + 0.025f, top - 0.025f, h);
                // The gold shimmers slightly, and its surface glows as it rises
                var shimmer = 0.9f + 0.1f * twinkle;
                var surface = level > 0 && level < 1 && s > TickSeconds ? MathF.Exp(-Sq((h - top) / 0.03f)) * 0.5f : 0;
                var colour = Rgb.Lerp(background, Gold * (gold * shimmer), filled) + Gold * surface;

                if (number != null && _view.Weight[i] > 0)
                {
                    var ink = number.Sample(_view.U[i], _tree.Z[i]).R * _view.Weight[i] * numberBrightness;
                    colour = Rgb.Lerp(colour, Digits, Clamp01(ink));
                }
                frame.Set(i, colour);
            }
        }

        // ---- Midnight and after

        private void RenderCelebration(float since, float dt, ColourBuffer frame)
        {
            if (since >= _fireworksSeconds)
            {
                IsFinished = true;
                frame.Clear();
                return;
            }

            frame.Clear();
            // Midnight: a white burst rolling down from the tip, each LED fading to warm gold and out after it's hit
            if (since < 3)
            {
                for (var i = 0; i < _tree.Count; i++)
                {
                    var hitAt = (1 - _tree.Height[i]) * WaveSeconds;
                    if (since < hitAt) continue;
                    var age = since - hitAt;
                    var flash = MathF.Exp(-age * 2.4f);
                    frame.Set(i, Rgb.Lerp(Gold, Rgb.White, flash) * (flash * 0.95f + 0.05f * Clamp01(1 - age / 2)));
                }
            }

            // The fireworks (several displays at once), fading out at the end
            var fade = Clamp01((float)(_fireworksSeconds - since) / FadeOutSeconds);
            foreach (var show in _shows)
            {
                if (since < show.StartsAfter || since >= show.EndsAfter + 4) continue;
                show.Effect ??= new FireworksEffect(_tree, _fireworkColours, FestivePalette, _orientation);
                show.Time += dt;
                show.Effect.Render(show.Time, dt, show.Frame);
                // A display that's ending fades out over a few seconds (the last one's fade is the whole effect's)
                var amount = fade * Clamp01((show.EndsAfter + 3 - since) / 3);
                if (show.EndsAfter >= _fireworksSeconds) amount = fade;
                for (var i = 0; i < _tree.Count; i++)
                {
                    frame.Add(i, show.Frame.R[i] * amount, show.Frame.G[i] * amount, show.Frame.B[i] * amount);
                }
            }
        }

        private static float Sq(float v) => v * v;
    }
}
