using Unity.Mathematics;

namespace LunarDeploy.Combat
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

        private static float ClosestSq(float2 offset, float2 relativeVelocity, float duration)
        {
            var speedSq = math.lengthsq(relativeVelocity);
            var time = speedSq > 0f ? math.clamp(-math.dot(offset, relativeVelocity) / speedSq, 0f, duration) : 0f;
            return math.lengthsq(offset + relativeVelocity * time);
        }
    }
}
