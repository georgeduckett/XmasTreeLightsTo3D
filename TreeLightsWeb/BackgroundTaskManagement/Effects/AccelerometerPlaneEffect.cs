using System.Numerics;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Splits the tree into two colours along a plane through its centre whose orientation matches the phone's accelerometer.
    /// When no phone is actively sending readings, defaults to a horizontal plane so both colours remain visible.
    /// </summary>
    public sealed class AccelerometerPlaneEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours animationColours) : ITreeEffect
    {
        private readonly float _centreZ = tree.ZMax / 2f;
        private Vector3 _normal = Vector3.UnitZ;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var first = animationColours["One half"];
            var second = animationColours["Other half"];

            var snapshot = motion.Read();
            var target = snapshot.IsLive
                ? snapshot.ScreenPlaneNormal(orientation()) ?? Vector3.UnitZ
                : Vector3.UnitZ;

            // Smooth out tiny hand tremors and sensor noise while staying responsive
            var blend = 1f - MathF.Exp(-dt * 12f);
            var smoothed = Vector3.Lerp(_normal, target, blend);
            _normal = smoothed.LengthSquared() > 1e-6f ? Vector3.Normalize(smoothed) : target;

            float nx = _normal.X, ny = _normal.Y, nz = _normal.Z;
            for (var i = 0; i < tree.Count; i++)
            {
                var side = tree.X[i] * nx + tree.Y[i] * ny + (tree.Z[i] - _centreZ) * nz;
                frame.Set(i, side >= 0 ? first : second);
            }
        }
    }
}
