using Unity.Mathematics;

namespace BachAta.Showcase
{
    /// <summary>
    /// The showcase autopilot's steering: seek a goal, pushed off by every threat's predicted path.
    /// Headings are unitless (about 1 = full speed toward the goal); the director turns them into a target.
    /// </summary>
    internal static class ShowcasePilot
    {
        /// <summary>Toward the goal, easing off inside one unit so the ship settles instead of orbiting.</summary>
        internal static float2 Seek(float2 ship, float2 goal)
        {
            var offset = goal - ship;
            return math.normalizesafe(offset) * math.min(1f, math.length(offset));
        }

        /// <summary>
        /// Away from where a threat passes closest within <paramref name="horizon"/> seconds: zero
        /// beyond <paramref name="radius"/>, growing to 1 at contact. A threat dead on course pushes sideways-down.
        /// </summary>
        internal static float2 Avoid(float2 ship, float2 threat, float2 velocity, float radius, float horizon)
        {
            var speedSq = math.lengthsq(velocity);
            var closestAt = speedSq > 0f ? math.clamp(math.dot(ship - threat, velocity) / speedSq, 0f, horizon) : 0f;
            var away = ship - (threat + velocity * closestAt);
            var distance = math.length(away);
            if (distance >= radius)
            {
                return float2.zero;
            }

            var strength = 1f - distance / radius;
            var direction = distance > 1e-4f ? away / distance : math.normalize(new float2(1f, -1f));
            return direction * strength * strength;
        }
    }
}
