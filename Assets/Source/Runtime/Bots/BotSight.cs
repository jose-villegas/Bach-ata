using System.Collections.Generic;
using BachAta.Bosses;
using BachAta.Looms;
using Unity.Mathematics;

namespace BachAta.Bots
{
    /// <summary>
    /// What a bot has seen, frame by frame: the threats near the ship. It acts on the field as it
    /// was a reaction time ago, moved on along each threat's own velocity, as people carry straight
    /// motion forward. So a bullet fired, or a turn, reaches the bot only after its reaction time.
    /// </summary>
    internal sealed class BotSight
    {
        private readonly Queue<BotGlimpse> glimpses = new();
        private readonly Stack<BotGlimpse> spare = new();
        private BotGlimpse seen;

        internal BotGlimpse Look(float time)
        {
            var view = spare.Count > 0 ? spare.Pop() : new BotGlimpse();
            view.Reset(time);
            glimpses.Enqueue(view);
            return view;
        }

        /// <summary>
        /// The threats as the bot sees them at <paramref name="time"/>: the latest glimpse at least
        /// <paramref name="reactionTime"/> old, each threat moved on to now. Nothing before the first
        /// glimpse is that old.
        /// </summary>
        internal BotGlimpse Recall(float time, float reactionTime, List<BotThreat> into)
        {
            while (glimpses.Count > 0 && glimpses.Peek().Time <= time - reactionTime)
            {
                Forget(seen);
                seen = glimpses.Dequeue();
            }

            into.Clear();
            if (seen == null)
            {
                return null;
            }

            seen.Age = time - seen.Time;
            foreach (var threat in seen.Threats)
            {
                into.Add(new BotThreat(threat.Position + threat.Velocity * seen.Age, threat.Velocity, threat.Radius,
                    threat.IsBullet, threat.ThreadSide, threat.IsBossPart));
            }

            seen.RecallFolds(into);
            return seen;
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

        private void Forget(BotGlimpse glimpse)
        {
            if (glimpse != null)
            {
                spare.Push(glimpse);
            }
        }
    }

    // Keep warnings with their original clocks so the pilot never reads a newer attack than it saw.
    internal sealed class BotGlimpse
    {
        internal readonly List<BotThreat> Threats = new();
        private readonly List<LoomFold> folds = new();
        internal float Time;
        internal float Age;
        internal BossArm Arm;
        internal BossSpecial Special;
        internal BossRoute Route;

        internal void Reset(float time)
        {
            Threats.Clear();
            folds.Clear();
            Time = time;
            Age = 0f;
            Arm = default;
            Special = default;
            Route = default;
        }

        internal void SeeFold(in LoomFold fold)
        {
            if (!fold.Spent && (fold.Moving || fold.CanBreak))
            {
                folds.Add(fold);
            }
        }

        internal void RecallFolds(List<BotThreat> into)
        {
            foreach (var fold in folds)
            {
                var elapsed = fold.Age + Age - fold.Settings.Warning;
                if (elapsed < 0f || elapsed >= fold.Settings.Sweep)
                {
                    continue;
                }

                var velocity = new float2(0f, -fold.Speed);
                var centre = fold.Centre + velocity * math.min(elapsed, Age);
                into.Add(new BotThreat(centre, velocity, fold.Settings.CoreRadius, false));
                into.Add(new BotThreat(centre, velocity, fold.Settings.HalfThickness, false, fold.Side));
            }
        }

        internal float2 ThroughGap(in BotShip ship, float2 goal, float berth)
        {
            foreach (var fold in folds)
            {
                var elapsed = fold.Age + Age - fold.Settings.Warning;
                var travel = math.clamp(elapsed, 0f, Age);
                var clearance = fold.Settings.CoreRadius + ship.Radius + berth;
                if (elapsed < fold.Settings.Sweep && fold.Centre.y - travel * fold.Speed >= ship.Position.y - clearance)
                {
                    var outside = (goal.x - fold.Centre.x) * fold.Side + clearance;
                    goal.x -= fold.Side * math.max(0f, outside);
                }
            }

            return goal;
        }
    }

    internal readonly struct BotThreat
    {
        public readonly float2 Position;
        public readonly float2 Velocity;

        /// <summary>Circle radius, or half the thickness of a Loom thread.</summary>
        public readonly float Radius;
        public readonly bool IsBullet;
        public readonly bool IsBossPart;
        public readonly float ThreadSide;

        public BotThreat(float2 position, float2 velocity, float radius, bool isBullet, float threadSide = 0f, bool isBossPart = false)
        {
            Position = position;
            Velocity = velocity;
            Radius = radius;
            IsBullet = isBullet;
            IsBossPart = isBossPart;
            ThreadSide = threadSide;
        }

        public float DistanceSq(float2 ship, float time)
        {
            var offset = ship - (Position + Velocity * time);
            return ThreadSide != 0f ? LoomFold.RowDistanceSq(offset, ThreadSide, Radius) : math.lengthsq(offset);
        }
    }
}
