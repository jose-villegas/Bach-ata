using BachAta.Bosses;
using BachAta.Looms;
using Unity.Mathematics;

namespace BachAta.Combat
{
    /// <summary>A stationary reaction interval followed by one constant velocity. Times are in seconds.</summary>
    internal readonly struct DodgePath
    {
        private readonly float2 start;
        private readonly float2 velocity;
        private readonly float wait;
        private readonly float travel;

        internal float2 End => start + velocity * travel;

        internal DodgePath(float2 start, float2 velocity, float delay, float horizon)
        {
            this.start = start;
            this.velocity = velocity;
            wait = math.clamp(delay, 0f, horizon);
            travel = horizon - wait;
        }

        /// <summary>Minimum squared center separation, including between simulation ticks.</summary>
        internal float SeparationSq(float2 position, float2 motion)
        {
            var offset = position - start;
            var duringWait = ClosestSq(offset, motion, wait);
            var duringMove = ClosestSq(offset + motion * wait, motion - velocity, travel);
            return math.min(duringWait, duringMove);
        }

        internal bool Crosses(in LoomFold fold, float radius)
        {
            var launch = math.max(0f, fold.Settings.Warning - fold.Age);
            var end = math.min(wait + travel, fold.Settings.Warning + fold.Settings.Sweep - fold.Age);
            return CrossesSegment(fold, radius, launch, math.min(wait, end) - launch, start, float2.zero)
                || CrossesSegment(fold, radius, math.max(launch, wait), end - math.max(launch, wait),
                    start + velocity * math.max(0f, launch - wait), velocity);
        }

        internal bool Crosses(in BossArm arm, float radius)
        {
            var from = math.max(0f, arm.UntilContact);
            var to = math.min(wait + travel, arm.UntilRelease);
            if (from > to)
            {
                return false;
            }

            var a = start + velocity * math.max(0f, from - wait);
            var b = start + velocity * math.max(0f, to - wait);
            var reach = arm.Action.Radius + radius;
            // Closest pair between the ship's path and the vertical capsule axis: either
            // endpoint against the other segment, or an intersection at the pin's X.
            var tip = new float2(0f, arm.HalfLength);
            var distance = math.min(math.lengthsq(arm.Offset(a)), math.lengthsq(arm.Offset(b)));
            distance = math.min(distance, ClosestSq(a - arm.Target - tip, b - a, 1f));
            distance = math.min(distance, ClosestSq(a - arm.Target + tip, b - a, 1f));
            if (math.abs(b.x - a.x) > 1e-5f)
            {
                var t = math.saturate((arm.Target.x - a.x) / (b.x - a.x));
                distance = math.min(distance, math.lengthsq(arm.Offset(math.lerp(a, b, t))));
            }

            return distance <= reach * reach;
        }

        internal bool Crosses(in BossSpecial special, float radius)
        {
            // Sample the moving edge at simulation cadence while holding the current shoulder.
            var steps = math.max(1, (int)math.ceil((wait + travel) * 60f));
            for (var i = 0; i <= steps; i++)
            {
                var ahead = i * (wait + travel) / steps;
                var position = start + velocity * math.max(0f, ahead - wait);
                if (special.Touches(position, radius, ahead))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool CrossesSegment(in LoomFold fold, float radius, float from, float duration, float2 ship, float2 heading)
        {
            if (duration < 0f)
            {
                return false;
            }

            var movingTime = math.min(from, fold.Age + from - fold.Settings.Warning);
            var delta = ship - fold.Centre + new float2(0f, movingTime * fold.Speed);
            var relative = heading + new float2(0f, fold.Speed);
            var reach = radius + fold.Settings.CoreRadius;
            if (ClosestSq(delta, relative, duration) <= reach * reach)
            {
                return true;
            }

            // Only the half-line extending outward from this surviving diamond is dangerous.
            var band = radius + fold.Settings.HalfThickness;
            var enter = 0f;
            var exit = duration;
            if (math.abs(relative.y) > 1e-5f)
            {
                var times = (new float2(-band, band) - delta.y) / relative.y;
                enter = math.max(enter, math.cmin(times));
                exit = math.min(exit, math.cmax(times));
            }
            else if (math.abs(delta.y) > band)
            {
                return false;
            }

            var edges = delta.x + heading.x * new float2(enter, exit);
            return enter <= exit && math.cmax(fold.Side * edges) + radius >= 0f;
        }

        private static float ClosestSq(float2 offset, float2 relativeVelocity, float duration)
        {
            var speedSq = math.lengthsq(relativeVelocity);
            var time = speedSq > 0f ? math.clamp(-math.dot(offset, relativeVelocity) / speedSq, 0f, duration) : 0f;
            return math.lengthsq(offset + relativeVelocity * time);
        }
    }
}
