using System.Numerics;
using TreeLightsWeb.BackgroundTaskManagement.Effects;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// The latest motion reading sent by a phone's browser (about 30 times a second through <see cref="TreeHub"/>):
    /// accelerometer with gravity (in m/s², W3C device coordinates) and optional orientation angles.
    /// Tracks which SignalR connection owns the stream so the phone that started an animation controls it.
    /// </summary>
    public sealed class PhoneMotion
    {
        private const double OwnershipTimeoutSeconds = 2.0;

        private readonly object _lock = new();
        private string? _ownerConnectionId;

        /// <summary>The score of the game being played with the phone (if any), for the phone's page to show.</summary>
        public PhoneGameStatus Game { get; } = new();

        private float _accelX, _accelY, _accelZ;
        private float? _alpha, _beta, _gamma;
        private long _updated = long.MinValue / 2;
        private bool _buttonDown;
        private int _buttonPresses;
        private Rgb? _chosenColour;
        private float? _brushSize;

        /// <summary>Gives control of the motion stream to <paramref name="connectionId"/> (the phone starting the animation).</summary>
        public void Claim(string connectionId)
        {
            lock (_lock)
            {
                _ownerConnectionId = connectionId;
                _updated = Environment.TickCount64;
            }
        }

        /// <summary>Releases control if <paramref name="connectionId"/> currently owns the motion stream.</summary>
        public void Release(string connectionId)
        {
            lock (_lock)
            {
                if (_ownerConnectionId == connectionId)
                {
                    _ownerConnectionId = null;
                    _buttonDown = false;
                    _chosenColour = null;
                    _brushSize = null;
                }
            }
        }

        /// <summary>
        /// Records a new reading from <paramref name="connectionId"/>. Ignored if another active connection owns the stream.
        /// </summary>
        public void Update(string connectionId, float accelX, float accelY, float accelZ,
                           float? alpha = null, float? beta = null, float? gamma = null)
        {
            lock (_lock)
            {
                var now = Environment.TickCount64;
                var secondsSinceUpdate = (now - _updated) / 1000.0;
                if (_ownerConnectionId != null && _ownerConnectionId != connectionId && secondsSinceUpdate < OwnershipTimeoutSeconds)
                {
                    return;
                }

                _ownerConnectionId = connectionId;
                _accelX = accelX;
                _accelY = accelY;
                _accelZ = accelZ;
                _alpha = alpha;
                _beta = beta;
                _gamma = gamma;
                _updated = now;
            }
        }

        /// <summary>
        /// Records the phone page's on-screen button being pressed or let go by <paramref name="connectionId"/> (ignored unless
        /// it owns the motion stream). Each press is counted, so a quick tap between two frames isn't missed.
        /// </summary>
        public void SetButton(string connectionId, bool down)
        {
            lock (_lock)
            {
                if (_ownerConnectionId != null && _ownerConnectionId != connectionId)
                {
                    return;
                }

                if (down && !_buttonDown)
                {
                    _buttonPresses++;
                }
                _buttonDown = down;
            }
        }

        /// <summary>
        /// Records a colour picked on the phone's screen by <paramref name="connectionId"/> (null to go back to the effect's own
        /// way of choosing it). Ignored unless it owns the motion stream.
        /// </summary>
        public void SetColour(string connectionId, Rgb? colour)
        {
            lock (_lock)
            {
                if (_ownerConnectionId != null && _ownerConnectionId != connectionId)
                {
                    return;
                }
                _chosenColour = colour;
            }
        }

        /// <summary>
        /// Records a brush size picked on the phone's screen by <paramref name="connectionId"/>, as a multiple of the effect's
        /// usual size (null to go back to the usual size). Ignored unless it owns the motion stream.
        /// </summary>
        public void SetBrushSize(string connectionId, float? size)
        {
            lock (_lock)
            {
                if (_ownerConnectionId != null && _ownerConnectionId != connectionId)
                {
                    return;
                }
                _brushSize = size is float s && float.IsFinite(s) ? Math.Clamp(s, 0.25f, 4f) : null;
            }
        }

        public PhoneMotionSnapshot Read()
        {
            lock (_lock)
            {
                var secondsSinceUpdate = (Environment.TickCount64 - _updated) / 1000.0;
                var live = _ownerConnectionId != null && secondsSinceUpdate < 2.0;
                return new PhoneMotionSnapshot(
                    _accelX, _accelY, _accelZ,
                    _alpha, _beta, _gamma,
                    secondsSinceUpdate,
                    _ownerConnectionId != null,
                    live && _buttonDown,
                    _buttonPresses,
                    _chosenColour,
                    _brushSize);
            }
        }
    }

    /// <summary>
    /// A point-in-time snapshot of the phone's accelerometer and optional orientation readings, plus its on-screen button:
    /// whether it's held now, and how many times it's been pressed in total (compare with an earlier count to spot taps), and
    /// any colour and brush size (a multiple of the usual size) picked on its screen.
    /// </summary>
    public readonly record struct PhoneMotionSnapshot(
        float AccelX, float AccelY, float AccelZ,
        float? Alpha, float? Beta, float? Gamma,
        double SecondsSinceUpdate, bool HasOwner,
        bool ButtonDown = false, int ButtonPresses = 0, Rgb? ChosenColour = null, float? BrushSize = null)
    {
        /// <summary>Whether the owning phone is actively sending readings (it stops when paused, stopped or closed).</summary>
        public bool IsLive => HasOwner && SecondsSinceUpdate < 2.0;

        /// <summary>
        /// The direction pointing straight up in world space, expressed in phone device coordinates, from the accelerometer
        /// (W3C convention: flat face up is (0, 0, +g); upright portrait is (0, +g, 0)).
        /// </summary>
        public bool TryGetUpVector(out Vector3 up)
        {
            var raw = new Vector3(AccelX, AccelY, AccelZ);
            var length = raw.Length();
            if (length < 0.5f || !float.IsFinite(length))
            {
                up = default;
                return false;
            }

            up = raw / length;
            return true;
        }

        /// <summary>
        /// The unit normal vector of a plane matching the phone's screen orientation, expressed in 3D tree coordinates
        /// relative to the viewer standing at <paramref name="orientation"/>.
        /// Uses the full W3C device orientation angles (alpha, beta, gamma) when available so yaw (rotating around
        /// the vertical axis) turns the plane around the tree and spinning upright like a steering wheel keeps it fixed;
        /// falls back to the gravity vector from the accelerometer if orientation angles aren't available.
        /// </summary>
        public Vector3? ScreenPlaneNormal(TreeOrientation orientation)
        {
            float nRight, nTowards, nUp;

            if (Alpha is float alphaDeg && Beta is float betaDeg && Gamma is float gammaDeg &&
                float.IsFinite(alphaDeg) && float.IsFinite(betaDeg) && float.IsFinite(gammaDeg))
            {
                // W3C DeviceOrientation intrinsic Z-X'-Y'' rotation: R = Rz(alpha) * Rx(beta) * Ry(gamma).
                // The screen normal is R * (0, 0, 1) in viewer-relative ENU frame (+X = right, -Y = towards viewer, +Z = up).
                const float degToRad = MathF.PI / 180f;
                var a = alphaDeg * degToRad;
                var b = betaDeg * degToRad;
                var g = gammaDeg * degToRad;

                var (sa, ca) = MathF.SinCos(a);
                var (sb, cb) = MathF.SinCos(b);
                var (sg, cg) = MathF.SinCos(g);

                nRight = ca * sg + sa * sb * cg;
                nTowards = -(sa * sg - ca * sb * cg);
                nUp = cb * cg;
            }
            else if (TryGetUpVector(out var u))
            {
                // Accelerometer-only fallback (cannot detect yaw around vertical axis).
                nRight = -u.X;
                nTowards = u.Y;
                nUp = u.Z;
            }
            else
            {
                return null;
            }

            return ToWorldVector(nRight, nTowards, nUp, orientation);
        }

        /// <summary>
        /// The unit direction pointing out of the top edge of the phone (device +Y axis), expressed in 3D tree coordinates
        /// relative to the viewer standing at <paramref name="orientation"/>.
        /// Uses the full W3C device orientation angles (alpha, beta, gamma) when available;
        /// falls back to the accelerometer gravity vector otherwise.
        /// </summary>
        public Vector3? PhoneTopDirection(TreeOrientation orientation)
        {
            float dRight, dTowards, dUp;

            if (Alpha is float alphaDeg && Beta is float betaDeg && Gamma is float gammaDeg &&
                float.IsFinite(alphaDeg) && float.IsFinite(betaDeg) && float.IsFinite(gammaDeg))
            {
                // W3C DeviceOrientation intrinsic Z-X'-Y'' rotation: R = Rz(alpha) * Rx(beta) * Ry(gamma).
                // The top edge of the phone is R * (0, 1, 0) in viewer-relative ENU frame (+X = right, -Y = towards viewer, +Z = up).
                const float degToRad = MathF.PI / 180f;
                var a = alphaDeg * degToRad;
                var b = betaDeg * degToRad;

                var (sa, ca) = MathF.SinCos(a);
                var (sb, cb) = MathF.SinCos(b);

                dRight = -sa * cb;
                dTowards = -(ca * cb);
                dUp = sb;
            }
            else if (TryGetUpVector(out var u))
            {
                // Accelerometer-only fallback: map pitch/tilt of the phone's top edge without yaw.
                dRight = -u.X;
                dTowards = -MathF.Sqrt(MathF.Max(0f, 1f - u.X * u.X - u.Y * u.Y));
                dUp = u.Y;
            }
            else
            {
                return null;
            }

            return ToWorldVector(dRight, dTowards, dUp, orientation);
        }

        /// <summary>
        /// Magnitude of dynamic acceleration (in m/s²) after subtracting Earth's gravity (9.81 m/s²).
        /// Useful for detecting how fast or hard the user is swinging the phone.
        /// </summary>
        public float LinearAccelerationMagnitude()
        {
            var raw = new Vector3(AccelX, AccelY, AccelZ);
            var length = raw.Length();
            if (!float.IsFinite(length) || length < 0.5f)
            {
                return 0f;
            }
            return MathF.Abs(length - 9.81f);
        }

        private static Vector3? ToWorldVector(float nRight, float nTowards, float nUp, TreeOrientation orientation)
        {
            var viewer = (-90 + orientation.FrontDirection) * MathF.PI / 180f;
            float towardsX = MathF.Cos(viewer), towardsY = MathF.Sin(viewer);
            float rightX = -towardsY, rightY = towardsX;
            if (orientation.Mirrored)
            {
                rightX = -rightX;
                rightY = -rightY;
            }

            var world = new Vector3(
                nRight * rightX + nTowards * towardsX,
                nRight * rightY + nTowards * towardsY,
                nUp);
            return world.LengthSquared() > 1e-6f ? Vector3.Normalize(world) : null;
        }
    }
}
