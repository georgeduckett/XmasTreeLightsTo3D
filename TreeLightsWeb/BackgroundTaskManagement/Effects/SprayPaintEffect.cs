using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Point the phone at the tree like a spray can and hold the on-screen button to spray paint onto the lights. The paint
    /// colour and the size of the spray (the brush) are picked on the phone's screen. The paint stays
    /// where it's sprayed, with a glossy wet sheen that dries off; a hard shake wipes the tree clean from the top down.
    /// While not spraying, a cursor the size of the brush, in the paint colour, shows where the can is pointing.
    /// With no phone connected it paints rainbow scribbles by itself and wipes them every so often.
    /// Its colour: "Cursor" (blended with the paint colour to show where the can is aimed).
    /// </summary>
    public sealed class SprayPaintEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        private const float PaintRate = 9f;          // how quickly a light takes on the paint colour (per second)
        private const float WetDrySeconds = 1.6f;
        private const float ShakeToWipe = 14f;       // m/s² of movement (on top of gravity) that counts as a shake
        private const float WipeSeconds = 1.1f;
        private const float DemoWipeEvery = 24f;

        private readonly Rgb[] _paint = new Rgb[tree.Count];
        private readonly float[] _wet = new float[tree.Count];
        private static readonly Rgb DefaultPaint = new(1, 0, 0);     // until the phone says which colour's picked (its first swatch)

        private readonly float _baseSprayRadius = MathF.Max(0.1f, tree.BaseRadius * 0.3f);
        private readonly Random _random = new();

        private Vector3 _dir;
        private bool _hasDirection;
        private float _hue;
        private float _brush = 1f;
        private float _wipeStart = float.NegativeInfinity;
        private float _lastShake = float.NegativeInfinity;
        private float _nextDemoWipe = DemoWipeEvery;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var control = new PhoneControl(tree, orientation());
            var snapshot = motion.Read();

            Vector3 targetDir;
            bool spraying;
            Rgb? picked = null;
            float targetHue;
            var targetBrush = 1f;
            if (snapshot.IsLive)
            {
                targetDir = snapshot.PhoneTopDirection(orientation()) ?? -control.Towards;
                spraying = snapshot.ButtonDown;
                targetHue = _hue;
                picked = snapshot.ChosenColour ?? DefaultPaint;
                targetBrush = snapshot.BrushSize ?? 1f;

                if (snapshot.LinearAccelerationMagnitude() > ShakeToWipe && t - _lastShake > WipeSeconds + 0.4f)
                {
                    _lastShake = t;
                    _wipeStart = t;
                }
            }
            else
            {
                targetDir = control.DemoAim(t * 1.6f);
                spraying = Fract(t / 3.1f) < 0.75f;
                targetHue = t * 0.07f;
                // Breathe the demo's brush size in and out a little
                targetBrush = 0.8f + 0.5f * (0.5f + 0.5f * MathF.Sin(t * 0.37f));
                if (t >= _nextDemoWipe)
                {
                    _wipeStart = t;
                    _nextDemoWipe = t + DemoWipeEvery;
                }
            }

            if (!_hasDirection)
            {
                _dir = targetDir;
                _hue = targetHue;
                _brush = targetBrush;
                _hasDirection = true;
            }
            else
            {
                var blend = 1f - MathF.Exp(-dt * 18f);
                var smoothed = Vector3.Lerp(_dir, targetDir, blend);
                _dir = smoothed.LengthSquared() > 1e-6f ? Vector3.Normalize(smoothed) : targetDir;
                // Smooth the hue the short way round the wheel
                var dh = Fract(targetHue - _hue + 0.5f) - 0.5f;
                _hue += dh * (1f - MathF.Exp(-dt * 10f));
                _brush += (targetBrush - _brush) * (1f - MathF.Exp(-dt * 8f));
            }

            var sprayRadius = _baseSprayRadius * _brush;

            var paintColour = picked ?? Rgb.FromHsv(_hue, 1f, 1f);
            var cursorColour = Rgb.Lerp(colours["Cursor"], paintColour, 0.55f);
            var hand = control.Hand;
            var wetDecay = MathF.Exp(-dt / WetDrySeconds * 3f);
            var paintBlend = 1f - MathF.Exp(-dt * PaintRate);
            var pulse = 0.45f + 0.25f * MathF.Sin(t * 9f);
            var outerRadius = sprayRadius * 1.6f;

            // A wipe clears the paint from the top down, with a bright line where it's wiping
            var wiping = t - _wipeStart < WipeSeconds;
            var wipeFront = wiping ? tree.ZMax * (1.1f - 1.25f * (t - _wipeStart) / WipeSeconds) : float.NegativeInfinity;

            for (var i = 0; i < tree.Count; i++)
            {
                // Distance from the line the can is pointing along (only in front of the can)
                var rx = tree.X[i] - hand.X;
                var ry = tree.Y[i] - hand.Y;
                var rz = tree.Z[i] - hand.Z;
                var along = MathF.Max(0f, rx * _dir.X + ry * _dir.Y + rz * _dir.Z);
                var px = rx - _dir.X * along;
                var py = ry - _dir.Y * along;
                var pz = rz - _dir.Z * along;
                var distance = MathF.Sqrt(px * px + py * py + pz * pz);

                var paint = _paint[i];
                var wet = _wet[i] * wetDecay;

                if (spraying && distance < outerRadius)
                {
                    var strength = 1f - SmoothStep(sprayRadius * 0.35f, sprayRadius, distance);
                    if (strength > 0f)
                    {
                        paint = Rgb.Lerp(paint, paintColour, paintBlend * strength);
                        wet = MathF.Max(wet, strength);
                    }
                    else if (_random.NextSingle() < dt * 2f)
                    {
                        // Overspray: the odd fleck of paint a little outside the main spray
                        paint = Rgb.Lerp(paint, paintColour, 0.8f);
                        wet = MathF.Max(wet, 0.6f);
                    }
                }

                if (wiping && tree.Z[i] > wipeFront)
                {
                    paint *= MathF.Exp(-dt * 14f);
                    wet = 0f;
                }

                _paint[i] = paint;
                _wet[i] = wet;

                // Dry paint glows steadily, wet paint has a whiter sheen
                var colour = paint * (0.8f + 0.2f * wet) + Rgb.Lerp(paint, Rgb.White, 0.5f) * (wet * 0.45f);

                if (!spraying && distance < sprayRadius)
                {
                    var onCursor = 1f - SmoothStep(sprayRadius * 0.3f, sprayRadius, distance);
                    colour = Rgb.Lerp(colour, cursorColour, onCursor * pulse + 0.25f * onCursor);
                }

                if (wiping)
                {
                    var line = 1f - SmoothStep(0f, tree.ZMax * 0.06f, MathF.Abs(tree.Z[i] - wipeFront));
                    if (line > 0f) colour = Rgb.Lerp(colour, Rgb.White, line * 0.8f);
                }

                frame.Set(i, colour);
            }
        }
    }
}
