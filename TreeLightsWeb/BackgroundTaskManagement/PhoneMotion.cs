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
        private float _accelX, _accelY, _accelZ;
        private float? _alpha, _beta, _gamma;
        private long _updated = long.MinValue / 2;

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

        public PhoneMotionSnapshot Read()
        {
            lock (_lock)
            {
                return new PhoneMotionSnapshot(
                    _accelX, _accelY, _accelZ,
                    _alpha, _beta, _gamma,
                    (Environment.TickCount64 - _updated) / 1000.0,
                    _ownerConnectionId != null);
            }
        }
    }

    /// <summary>A point-in-time snapshot of the phone's accelerometer and optional orientation readings.</summary>
    public readonly record struct PhoneMotionSnapshot(
        float AccelX, float AccelY, float AccelZ,
        float? Alpha, float? Beta, float? Gamma,
        double SecondsSinceUpdate, bool HasOwner)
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
        /// Flat face up produces (0, 0, 1); upright facing the viewer produces the vector towards the viewer;
        /// tilted left/right tilts towards the viewer's right/left.
        /// </summary>
        public Vector3? ScreenPlaneNormal(TreeOrientation orientation)
        {
            if (!TryGetUpVector(out var u))
            {
                return null;
            }

            // In the viewer's frame (right, towards viewer, world up), mapping the phone's screen normal (0, 0, 1)
            // using the accelerometer's world-up vector u gives (-u.X, u.Y, u.Z), which is already unit length.
            var nRight = -u.X;
            var nTowards = u.Y;
            var nUp = u.Z;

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
