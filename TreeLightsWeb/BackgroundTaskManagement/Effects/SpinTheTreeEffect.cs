using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Candy-cane stripes you can spin like a turntable: hold the on-screen button to grab the tree, turn the phone (round,
    /// like turning a dial) and the stripes turn with it; let go mid-turn to fling them spinning, slowing gradually. Tilting
    /// the phone forwards and back winds the stripes tighter or straightens them. The faster it spins the more the stripes
    /// blur together and the more sparks fly off its edges. Grabbing it while it's spinning stops it.
    /// With no phone connected it spins by itself, now and then getting another push.
    /// Its colour: "Stripes" (the palette's colours, or the one colour they've been given, alternating with white).
    /// </summary>
    public sealed class SpinTheTreeEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private const float Friction = 0.28f;          // per second
        private const float MaxSpin = 40f;             // radians a second

        private readonly Random _random = new();
        private readonly float[] _sparkle = new float[tree.Count];

        private float _angle;
        private float _spin;
        private float _twist = 0.8f;
        private float? _lastAlpha;
        private bool _wasGrabbing;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var snapshot = motion.Read();
            var direction = orientation().Mirrored ? -1f : 1f;

            if (snapshot.IsLive)
            {
                var grabbing = snapshot.ButtonDown;
                float turned = 0f;
                if (snapshot.Alpha is float alpha && float.IsFinite(alpha))
                {
                    if (_lastAlpha is float last)
                    {
                        // (the short way round, in case it passed 0°/360°)
                        turned = ((alpha - last + 540f) % 360f - 180f) * MathF.PI / 180f;
                    }
                    _lastAlpha = alpha;
                }

                if (grabbing)
                {
                    if (!_wasGrabbing) _spin = 0f;
                    _angle += turned * direction;
                    // How fast it's being turned, so letting go keeps it going at that speed
                    var current = dt > 0f ? turned * direction / dt : 0f;
                    _spin += (current - _spin) * (1f - MathF.Exp(-dt * 12f));
                }
                _wasGrabbing = grabbing;

                if (snapshot.Beta is float beta && float.IsFinite(beta))
                {
                    // Flat is no twist; tipping it 45° either way winds the stripes about two turns up the tree
                    var target = Math.Clamp(beta / 22f, -2.5f, 2.5f);
                    _twist += (target - _twist) * (1f - MathF.Exp(-dt * 6f));
                }

                if (!grabbing)
                {
                    _angle += _spin * dt;
                    _spin *= MathF.Exp(-dt * Friction);
                }
            }
            else
            {
                // Spins by itself, getting another push whenever it's slowed down
                if (MathF.Abs(_spin) < 0.6f) _spin = (_random.NextSingle() < 0.5f ? -1f : 1f) * (3f + 4f * _random.NextSingle());
                _angle += _spin * dt;
                _spin *= MathF.Exp(-dt * Friction);
                _twist += (0.8f + 0.6f * MathF.Sin(t * 0.3f) - _twist) * (1f - MathF.Exp(-dt * 2f));
                _lastAlpha = null;
                _wasGrabbing = false;
            }

            _spin = Math.Clamp(_spin, -MaxSpin, MaxSpin);
            _angle = WrapAngle(_angle);

            var palette = colours.Palette;
            var own = colours.Own("Stripes");
            var stripeColours = own is Rgb single ? [single, Rgb.White] : Enumerable.Range(0, Math.Max(2, palette.Count)).Select(k => palette[k % palette.Count]).ToArray();
            var stripes = stripeColours.Length * (stripeColours.Length <= 2 ? 3 : 2);
            var speed = MathF.Abs(_spin);
            // Spinning fast blurs the stripes into each other
            var softness = MathF.Min(0.5f, 0.06f + speed * 0.025f);
            var brightness = 0.75f + 0.25f * MathF.Min(1f, speed / 8f);
            var sparkChance = MathF.Max(0f, speed - 4f) * 0.012f * dt * 30f;
            var sparkDecay = MathF.Exp(-dt * 9f);

            for (var i = 0; i < tree.Count; i++)
            {
                var position = Fract((tree.Theta[i] - _angle) / Tau + _twist * tree.Height[i]) * stripes;
                var index = (int)position;
                var within = position - index;
                var colour = Rgb.Lerp(stripeColours[index % stripeColours.Length], stripeColours[(index + 1) % stripeColours.Length],
                                      SmoothStep(1f - softness, 1f, within)) * brightness;

                // Sparks fly off the outside when it's spinning fast
                var sparkle = _sparkle[i] * sparkDecay;
                if (tree.R[i] > tree.ConeRadius(tree.Z[i]) * 0.8f && _random.NextSingle() < sparkChance) sparkle = 1f;
                _sparkle[i] = sparkle;
                if (sparkle > 0.01f) colour = Rgb.Lerp(colour, Rgb.White, sparkle);

                frame.Set(i, colour);
            }
        }
    }
}
