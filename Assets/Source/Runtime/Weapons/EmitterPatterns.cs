using Unity.Mathematics;

namespace LunarDeploy.Weapons
{
    public enum EmitterPattern : byte
    {
        /// <summary>A fan centred on the player.</summary>
        Aimed,

        /// <summary>A fan pointing straight down.</summary>
        Fan,

        /// <summary>A full ring, evenly spaced.</summary>
        Radial,

        /// <summary>A ring whose start angle advances every volley.</summary>
        Spiral,
    }

    /// <summary>Burst-compatible bullet-pattern maths, kept pure so it is unit-testable.</summary>
    public static class EmitterPatterns
    {
        private const float Down = -math.PI / 2f;

        /// <summary>Unit direction of shot <paramref name="index"/> of <paramref name="count"/> in one volley.</summary>
        /// <param name="volleyAngle">Ring start angle (Radial/Spiral), in radians.</param>
        /// <param name="aim">Unit vector towards the target (Aimed only).</param>
        public static float2 Direction(EmitterPattern pattern, int index, int count, float spreadRadians, float volleyAngle, float2 aim)
        {
            float angle;
            switch (pattern)
            {
                case EmitterPattern.Radial:
                case EmitterPattern.Spiral:
                    angle = volleyAngle + index * (2f * math.PI / math.max(count, 1));
                    break;
                case EmitterPattern.Aimed:
                    angle = math.atan2(aim.y, aim.x) + FanOffset(index, count, spreadRadians);
                    break;
                default:
                    angle = Down + FanOffset(index, count, spreadRadians);
                    break;
            }

            math.sincos(angle, out var sin, out var cos);
            return new float2(cos, sin);
        }

        /// <summary>Angle offset of shot <paramref name="index"/> in a fan <paramref name="spreadRadians"/> wide, centred on 0.</summary>
        public static float FanOffset(int index, int count, float spreadRadians)
        {
            return count <= 1 ? 0f : (index / (float)(count - 1) - 0.5f) * spreadRadians;
        }

        internal static float2 ShotVelocity(in Emitter emitter, int index, int count, float2 aim)
        {
            return Direction(emitter.Pattern, index, count, emitter.SpreadRadians, emitter.VolleyAngle, aim) * emitter.BulletSpeed;
        }
    }
}
