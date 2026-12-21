using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The phone is a magic wand: a glowing orb shows where it's pointing on the tree, trailing glitter as it moves. Hold the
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
        private readonly PhoneTrigger _trigger = new(tree, motion, orientation);
        private readonly SparkSystem _sparks = new(tree);
        private readonly float _orbRadius = MathF.Max(0.1f, tree.BaseRadius * 0.3f);

        private Vector3 _orb;
        private bool _hasOrb;
        private float _burstColourPosition;
        private float _trailDebt;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var fire = _trigger.Update(t, dt);
            var aim = _trigger.Aim;
            var charge = _trigger.Charge;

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

            var glitter = colours["Glitter"];
            _trailDebt += dt * 10f + Vector3.Distance(previousOrb, _orb) * 60f;
            var random = _sparks.Random;
            while (_trailDebt >= 1f)
            {
                _trailDebt -= 1f;
                _sparks.Add(new SparkSystem.Spark
                {
                    Position = Vector3.Lerp(previousOrb, _orb, random.NextSingle()) + _sparks.RandomInBall(_orbRadius * 0.5f),
                    Velocity = _sparks.RandomInBall(0.25f) + new Vector3(0, 0, -0.1f),
                    Life = 0.4f + random.NextSingle() * 0.6f,
                    Colour = random.NextSingle() < 0.7f ? glitter : Rgb.Lerp(glitter, Rgb.White, 0.6f),
                    Glitter = true,
                });
            }

            if (fire > 0f)
            {
                _burstColourPosition = Fract(_burstColourPosition + 0.29f);
                _sparks.Burst(_orb, colours.Through("Bursts", _burstColourPosition), glitter, fire);
            }

            _sparks.Simulate(dt);
            frame.Clear();
            _sparks.Draw(frame);

            // The orb: swelling, flickering and whitening as it charges
            var flicker = charge > 0f ? 0.8f + 0.2f * MathF.Sin(t * (25f + 30f * charge)) : 0.85f + 0.15f * MathF.Sin(t * 4f);
            SparkSystem.Glow(tree, frame, _orb, _orbRadius * (1f + 1.2f * charge),
                             Rgb.Lerp(colours["Wand"], Rgb.White, 0.6f * charge), 1.1f * flicker * (0.8f + 0.5f * charge));
        }
    }
}
