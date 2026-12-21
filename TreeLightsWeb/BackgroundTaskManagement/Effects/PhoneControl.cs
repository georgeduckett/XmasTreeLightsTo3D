using System.Numerics;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Geometry shared by the phone-controlled effects: which way the person holding the phone is from the tree, where the
    /// phone is assumed to be (the same spot <see cref="LightsaberEffect"/> uses: back from the front of the tree, a third of
    /// the way up), where the phone is pointing in the tree, and how the phone's own axes map onto the tree.
    /// </summary>
    public readonly struct PhoneControl
    {
        /// <summary>How far in front of the trunk the phone is assumed to be, in multiples of the tree's base radius.</summary>
        public const float HandDistance = 3.5f;

        /// <summary>Horizontal unit vector from the tree towards the person standing at the front.</summary>
        public Vector3 Towards { get; }

        /// <summary>Horizontal unit vector to the right, as seen by the person standing at the front.</summary>
        public Vector3 Right { get; }

        /// <summary>Where the phone is assumed to be, in tree coordinates.</summary>
        public Vector3 Hand { get; }

        private readonly TreeGeometry _tree;

        public PhoneControl(TreeGeometry tree, TreeOrientation orientation)
        {
            _tree = tree;
            var viewerAngle = (-90 + orientation.FrontDirection) * MathF.PI / 180f;
            Towards = new Vector3(MathF.Cos(viewerAngle), MathF.Sin(viewerAngle), 0f);
            var right = new Vector3(-Towards.Y, Towards.X, 0f);
            Right = orientation.Mirrored ? -right : right;
            Hand = Towards * (tree.BaseRadius * HandDistance) + new Vector3(0f, 0f, tree.ZMax * 0.35f);
        }

        /// <summary>
        /// The point on the tree the phone is pointing at along <paramref name="direction"/> (a unit vector from
        /// <see cref="Hand"/>): where the pointing line first reaches the cone the lights are on (so it's on the side facing the
        /// person, where the lights can show it), or, if it misses the tree, the nearest point of the tree to the line.
        /// </summary>
        public Vector3 AimPoint(Vector3 direction)
        {
            var maxAlong = _tree.BaseRadius * HandDistance * 2.5f;
            var step = MathF.Max(0.01f, _tree.BaseRadius * 0.04f);
            for (var along = 0f; along < maxAlong; along += step)
            {
                var p = Hand + direction * along;
                if (p.Z >= 0f && p.Z <= _tree.ZMax && p.X * p.X + p.Y * p.Y <= Square(_tree.ConeRadius(p.Z)))
                {
                    return p;
                }
            }
            return ClosestToTrunk(direction);
        }

        private static float Square(float v) => v * v;

        /// <summary>Where the line from <see cref="Hand"/> along <paramref name="direction"/> passes closest to the trunk, kept inside the tree.</summary>
        private Vector3 ClosestToTrunk(Vector3 direction)
        {
            var horizontal = direction.X * direction.X + direction.Y * direction.Y;
            float along;
            if (horizontal < 1e-4f)
            {
                along = _tree.BaseRadius * HandDistance;
            }
            else
            {
                along = -(Hand.X * direction.X + Hand.Y * direction.Y) / horizontal;
            }
            along = Math.Clamp(along, 0f, _tree.BaseRadius * HandDistance * 3f);
            return KeepInside(Hand + direction * along, 1f);
        }

        /// <summary>
        /// A demo aim, for when no phone is connected: a slow wander over the front of the tree.
        /// </summary>
        public Vector3 DemoAim(float t)
        {
            var yaw = MathF.Sin(t * 0.53f) * 0.22f + MathF.Sin(t * 1.27f) * 0.06f;
            var pitch = 0.12f + MathF.Sin(t * 0.71f + 1f) * 0.24f;
            return Vector3.Normalize(-Towards + Right * MathF.Tan(yaw) + Vector3.UnitZ * MathF.Tan(pitch));
        }

        /// <summary>
        /// A point moved (if need be) to be inside the tree's cone, scaled by <paramref name="radiusScale"/>, and between its
        /// bottom and top.
        /// </summary>
        public Vector3 KeepInside(Vector3 point, float radiusScale)
        {
            var z = Math.Clamp(point.Z, 0f, _tree.ZMax);
            var maxR = _tree.ConeRadius(z) * radiusScale;
            var r = MathF.Sqrt(point.X * point.X + point.Y * point.Y);
            if (r > maxR && r > 1e-6f)
            {
                point.X *= maxR / r;
                point.Y *= maxR / r;
            }
            point.Z = z;
            return point;
        }

        /// <summary>
        /// A direction given in the phone's own axes (W3C: +X out of its right edge, +Y out of its top, +Z out of its screen)
        /// as a direction in the tree, as if the phone were a window held upright in front of the tree: its right edge to the
        /// viewer's right, its top up the tree and its screen facing the viewer.
        /// </summary>
        public Vector3 FromPhoneAxes(Vector3 phone) => Right * phone.X + Vector3.UnitZ * phone.Y + Towards * phone.Z;
    }
}
