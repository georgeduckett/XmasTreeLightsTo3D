using System.Numerics;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Lets a user stand in front of the tree and wave their phone like a lightsaber whose blade extends out of the top edge.
    /// Slices through the tree along the blade's path, lighting up LEDs along the cut with molten glowing edges that fade
    /// swiftly behind the moving blade. Faster swings detected by the accelerometer slightly widen and intensify the hot edge.
    /// When no phone is actively streaming, performs a gentle demo slash across the tree.
    /// </summary>
    public sealed class LightsaberEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours animationColours) : ITreeEffect
    {
        private const float CoreCoolRate = 4.6f;
        private const float EdgeCoolRate = 2.7f;
        private const float DirectionSmoothing = 24f;
        private const float SubstepAngle = 0.04f;
        private const int MaxSubsteps = 12;
        private const float HiltDistanceMultiplier = 3.5f;

        private readonly float[] _coreHeat = new float[tree.Count];
        private readonly float[] _edgeHeat = new float[tree.Count];
        private readonly float _bladeLength = tree.BaseRadius * (HiltDistanceMultiplier + 3.0f) + tree.ZMax;
        private readonly float _coreRadius = MathF.Max(0.05f, tree.BaseRadius * 0.14f);
        private readonly float _edgeRadius = MathF.Max(0.12f, tree.BaseRadius * 0.34f);

        private Vector3 _dir;
        private Vector3 _prevDir;
        private bool _hasDirection;
        private float _swing;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var bladeColour = animationColours["Blade"];
            var hotEdgeColour = animationColours["Hot edge"];

            var orient = orientation();
            var viewerAngle = (-90 + orient.FrontDirection) * MathF.PI / 180f;
            var towards = new Vector3(MathF.Cos(viewerAngle), MathF.Sin(viewerAngle), 0f);
            var right = new Vector3(-towards.Y, towards.X, 0f);
            if (orient.Mirrored)
            {
                right = -right;
            }

            // Hilt position fixed well back in front of the tree so the beam aligns naturally as the user aims across it.
            var hilt = towards * (tree.BaseRadius * HiltDistanceMultiplier) + new Vector3(0f, 0f, tree.ZMax * 0.35f);

            var snapshot = motion.Read();
            Vector3 targetDir;
            float rawSwing;
            if (snapshot.IsLive)
            {
                targetDir = snapshot.PhoneTopDirection(orient) ?? DefaultAim(towards);
                rawSwing = snapshot.LinearAccelerationMagnitude();
            }
            else
            {
                // Gentle figure-8 demo slash when no phone is actively streaming.
                var yaw = MathF.Sin(t * 1.6f) * 0.42f;
                var pitch = 0.16f + MathF.Sin(t * 3.2f) * 0.28f;
                targetDir = Vector3.Normalize(-towards + right * MathF.Tan(yaw) + Vector3.UnitZ * MathF.Tan(pitch));
                rawSwing = 0f;
            }

            if (!_hasDirection)
            {
                _dir = targetDir;
                _prevDir = targetDir;
                _hasDirection = true;
            }
            else
            {
                _prevDir = _dir;
                var blend = 1f - MathF.Exp(-dt * DirectionSmoothing);
                var smoothed = Vector3.Lerp(_dir, targetDir, blend);
                _dir = smoothed.LengthSquared() > 1e-6f ? Vector3.Normalize(smoothed) : targetDir;
            }

            // Smooth accelerometer swing intensity to slightly widen and brighten fast slashes.
            var targetSwing = EffectMaths.Clamp01(rawSwing / 12f);
            var swingBlend = targetSwing > _swing ? 1f - MathF.Exp(-dt * 20f) : 1f - MathF.Exp(-dt * 6f);
            _swing += (targetSwing - _swing) * swingBlend;

            // Cool existing cut heat swiftly.
            var coreDecay = MathF.Exp(-dt * CoreCoolRate);
            var edgeDecay = MathF.Exp(-dt * EdgeCoolRate);

            // Substep along the swept blade arc so fast swings draw a continuous cut with no gaps.
            var dot = Math.Clamp(Vector3.Dot(_prevDir, _dir), -1f, 1f);
            var angle = MathF.Acos(dot);
            var steps = Math.Clamp((int)MathF.Ceiling(angle / SubstepAngle), 1, MaxSubsteps);

            var activeEdgeRadius = _edgeRadius * (1f + 0.35f * _swing);
            var activeEdgeRadiusSq = activeEdgeRadius * activeEdgeRadius;
            var coreRadiusSq = _coreRadius * _coreRadius;

            float hx = hilt.X, hy = hilt.Y, hz = hilt.Z;
            var stepDirs = new Vector3[steps];
            for (var s = 0; s < steps; s++)
            {
                var frac = (s + 1f) / steps;
                var interpolated = Vector3.Lerp(_prevDir, _dir, frac);
                stepDirs[s] = interpolated.LengthSquared() > 1e-6f ? Vector3.Normalize(interpolated) : _dir;
            }

            var currentDir = stepDirs[^1];

            for (var i = 0; i < tree.Count; i++)
            {
                var coreHeat = _coreHeat[i] * coreDecay;
                var edgeHeat = _edgeHeat[i] * edgeDecay;

                var rx = tree.X[i] - hx;
                var ry = tree.Y[i] - hy;
                var rz = tree.Z[i] - hz;
                var relLenSq = rx * rx + ry * ry + rz * rz;

                var minDistSq = float.MaxValue;
                var currentDistSq = float.MaxValue;

                for (var s = 0; s < steps; s++)
                {
                    var d = stepDirs[s];
                    var proj = rx * d.X + ry * d.Y + rz * d.Z;
                    if (proj < 0f) proj = 0f;
                    else if (proj > _bladeLength) proj = _bladeLength;

                    var dx = rx - d.X * proj;
                    var dy = ry - d.Y * proj;
                    var dz = rz - d.Z * proj;
                    var distSq = dx * dx + dy * dy + dz * dz;

                    if (distSq < minDistSq) minDistSq = distSq;
                    if (s == steps - 1) currentDistSq = distSq;
                }

                // Igniting the cut along the blade path and superheating its edges.
                if (minDistSq <= activeEdgeRadiusSq && relLenSq > 1e-6f)
                {
                    var minDist = MathF.Sqrt(minDistSq);
                    if (minDistSq <= coreRadiusSq)
                    {
                        var hit = 1f - 0.25f * (minDist / _coreRadius);
                        if (hit > coreHeat) coreHeat = hit;
                        if (1f > edgeHeat) edgeHeat = 1f;
                    }
                    else
                    {
                        var edgeFalloff = 1f - EffectMaths.SmoothStep(_coreRadius, activeEdgeRadius, minDist);
                        var hot = edgeFalloff * (0.88f + 0.12f * _swing);
                        if (hot > edgeHeat) edgeHeat = hot;
                    }
                }

                _coreHeat[i] = coreHeat;
                _edgeHeat[i] = edgeHeat;

                if (coreHeat < 0.004f && edgeHeat < 0.004f)
                {
                    frame.Set(i, 0f, 0f, 0f);
                    continue;
                }

                // Glowing molten edge: bright amber-orange at peak heat, cooling swiftly to deep ember red.
                var edgeBrightness = edgeHeat * edgeHeat;
                var edgeHot = Rgb.Lerp(hotEdgeColour, new Rgb(1f, 0.85f, 0.35f), EffectMaths.SmoothStep(0.55f, 1f, edgeHeat));
                var colour = edgeHot * (edgeBrightness * 1.15f);

                // Blade-coloured trail fading from white-hot core into the blade colour and then molten edge.
                if (coreHeat > 0.004f)
                {
                    var coreTint = Rgb.Lerp(bladeColour, Rgb.White, 0.6f * coreHeat);
                    colour = Rgb.Lerp(colour, coreTint * (0.85f + 0.4f * coreHeat), EffectMaths.Clamp01(coreHeat * 1.25f));
                }

                // Extra crisp white-hot core right where the active blade is slicing right now.
                if (currentDistSq <= coreRadiusSq)
                {
                    var onBlade = 1f - MathF.Sqrt(currentDistSq) / _coreRadius;
                    colour = Rgb.Lerp(colour, Rgb.White, onBlade * 0.75f);
                }

                frame.Set(i, colour);
            }
        }

        private static Vector3 DefaultAim(Vector3 towards) =>
            Vector3.Normalize(-towards + Vector3.UnitZ * 0.28f);
    }
}
