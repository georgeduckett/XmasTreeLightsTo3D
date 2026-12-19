using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The usual controls for a phone effect you point and fire: where the phone is pointing on the tree, and when it fires.
    /// Holding the on-screen button charges (up to <see cref="Charge"/> 1) and letting go fires with that much power; a tap too
    /// quick to see held fires a small one, and (if <c>flickFires</c>) so does a sharp flick of the phone.
    /// With no phone connected it follows a demo: wandering over the tree, charging and firing by itself.
    /// </summary>
    public sealed class PhoneTrigger(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        float chargeSeconds = 1.4f,
        bool flickFires = true)
    {
        public const float TapPower = 0.2f;
        public const float FlickPower = 0.45f;
        private const float FlickThreshold = 16f;     // m/s² of movement (on top of gravity) that counts as a flick
        private const float FlickCooldown = 0.45f;

        private bool _wasDown;
        private int? _lastPresses;
        private float _lastFlick = float.NegativeInfinity;

        /// <summary>The geometry for where the person is standing (as of the last update).</summary>
        public PhoneControl Control { get; private set; } = new(tree, orientation());

        /// <summary>Which way the phone is pointing (a unit vector from <see cref="PhoneControl.Hand"/>).</summary>
        public Vector3 Direction { get; private set; } = -Vector3.UnitY;

        /// <summary>Where on the tree the phone is pointing.</summary>
        public Vector3 Aim { get; private set; }

        /// <summary>Whether a phone is connected and streaming (otherwise it's the demo).</summary>
        public bool IsLive { get; private set; }

        /// <summary>Whether the button is held.</summary>
        public bool Down { get; private set; }

        /// <summary>How charged it is (0 to 1) while the button is held.</summary>
        public float Charge { get; private set; }

        /// <summary>
        /// Reads the phone and returns the power to fire with this frame (0 for none).
        /// </summary>
        /// <param name="demoAim">For the demo: which way to point at time t (default: a slow wander over the front).</param>
        /// <param name="demoDown">For the demo: whether the button's held at time t (default: charge, fire, repeat).</param>
        public float Update(float t, float dt, Func<float, Vector3>? demoAim = null, Func<float, bool>? demoDown = null)
        {
            Control = new PhoneControl(tree, orientation());
            var snapshot = motion.Read();
            IsLive = snapshot.IsLive;

            var fire = 0f;
            if (IsLive)
            {
                Direction = snapshot.PhoneTopDirection(orientation()) ?? -Control.Towards;
                Down = snapshot.ButtonDown;

                var newPresses = _lastPresses is int last ? snapshot.ButtonPresses - last : 0;
                _lastPresses = snapshot.ButtonPresses;
                if (newPresses > 0 && !Down && !_wasDown)
                {
                    fire = TapPower;
                }

                if (flickFires && !Down && snapshot.LinearAccelerationMagnitude() > FlickThreshold && t - _lastFlick > FlickCooldown)
                {
                    _lastFlick = t;
                    fire = MathF.Max(fire, FlickPower);
                }
            }
            else
            {
                Direction = demoAim?.Invoke(t) ?? Control.DemoAim(t);
                Down = demoDown?.Invoke(t) ?? DefaultDemoDown(t);
                _lastPresses = null;
            }

            if (Down)
            {
                Charge = MathF.Min(1f, Charge + dt / chargeSeconds);
            }
            else if (_wasDown)
            {
                fire = MathF.Max(fire, MathF.Max(TapPower, Charge));
                Charge = 0f;
            }
            _wasDown = Down;

            Aim = Control.AimPoint(Direction);
            return fire;
        }

        /// <summary>Charges for a varying while, then fires, every 2.6 seconds.</summary>
        public static bool DefaultDemoDown(float t)
        {
            var cycle = Fract(t / 2.6f);
            return cycle > 0.35f && cycle < 0.35f + 0.6f * (0.4f + 0.6f * Fract(MathF.Floor(t / 2.6f) * 0.618f));
        }
    }
}
