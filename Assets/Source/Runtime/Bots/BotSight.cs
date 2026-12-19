using System.Collections.Generic;
using Unity.Mathematics;

namespace LunarDeploy.Bots
{
    /// <summary>
    /// What a bot has seen, frame by frame: the threats near the ship. It acts on the field as it
    /// was a reaction time ago, moved on along each threat's own velocity, as people carry straight
    /// motion forward. So a bullet fired, or a turn, reaches the bot only after its reaction time.
    /// </summary>
    internal sealed class BotSight
    {
        private readonly Queue<Glimpse> glimpses = new();
        private readonly Stack<List<BotThreat>> spare = new();
        private Glimpse seen;

        /// <summary>Starts this frame's glimpse, taken at <paramref name="time"/>: add its threats to the list returned.</summary>
        internal List<BotThreat> Look(float time)
        {
            var threats = spare.Count > 0 ? spare.Pop() : new List<BotThreat>();
            threats.Clear();
            glimpses.Enqueue(new Glimpse(time, threats));
            return threats;
        }

        /// <summary>
        /// The threats as the bot sees them at <paramref name="time"/>: the latest glimpse at least
        /// <paramref name="reactionTime"/> old, each threat moved on to now. Nothing before the first
        /// glimpse is that old.
        /// </summary>
        internal void Recall(float time, float reactionTime, List<BotThreat> into)
        {
            while (glimpses.Count > 0 && glimpses.Peek().Time <= time - reactionTime)
            {
                Forget(seen);
                seen = glimpses.Dequeue();
            }

            into.Clear();
            if (seen.Threats == null)
            {
                return;
            }

            var age = time - seen.Time;
            foreach (var threat in seen.Threats)
            {
                into.Add(new BotThreat(threat.Position + threat.Velocity * age, threat.Velocity, threat.Radius, threat.IsBullet));
            }
        }

        /// <summary>Forgets everything, as at the start of a run.</summary>
        internal void Clear()
        {
            Forget(seen);
            seen = default;
            while (glimpses.Count > 0)
            {
                Forget(glimpses.Dequeue());
            }
        }

        private void Forget(Glimpse glimpse)
        {
            if (glimpse.Threats != null)
            {
                spare.Push(glimpse.Threats);
            }
        }

        private readonly struct Glimpse
        {
            public readonly float Time;
            public readonly List<BotThreat> Threats;

            public Glimpse(float time, List<BotThreat> threats)
            {
                Time = time;
                Threats = threats;
            }
        }
    }

    internal readonly struct BotThreat
    {
        public readonly float2 Position;
        public readonly float2 Velocity;

        /// <summary>Its hitbox: it touches the ship when their centres are closer than the two radii.</summary>
        public readonly float Radius;
        public readonly bool IsBullet;

        public BotThreat(float2 position, float2 velocity, float radius, bool isBullet)
        {
            Position = position;
            Velocity = velocity;
            Radius = radius;
            IsBullet = isBullet;
        }
    }
}
