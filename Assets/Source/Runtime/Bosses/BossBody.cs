using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal enum BossGoal : byte
    {
        None,
        Core,
        Dismantle,
    }

    internal enum BossRole : byte
    {
        Frame,
        Core,
        Projector,
        Drive,
        Brood,
        Fan,
        Spiral,
        Aimed,
    }

    [System.Flags]
    internal enum BossTrait : ushort
    {
        Branch = 1,
        Halo = 2,
        Spine = 4,
        Pincer = 8,
        Comet = 16,
        Wing = 32,
        Carrier = 64,
        Octopus = 128,
        Spider = 256,
    }

    internal struct BossPart : IComponentData
    {
        public BossRole Role;
    }

    // Keep indices stable for the pose solver after the armor has fallen off.
    [InternalBufferCapacity(0)]
    internal struct BossJoint : IBufferElementData
    {
        public int Parent;
        // A brace follows two joints without feeding rotation back into the parent chain.
        public int Brace;
        public float2 Offset;
        public float Swing;
        public float Lag;
        public float Fin;
        public int StepGroup;
        public float Lift;
        public BossPulse Pulse;
        public BossTrait Trait;
        public BossRole Role;
        public Entity Part;
        public float2 Position;
        public float Turn;
        public int Pair;
        public float Fold;
        public bool Detached;

        internal readonly float Size => 1f - Fold;
    }

    internal struct BossBody : IComponentData
    {
        public uint Seed;
        public bool Fallback;
        public float2 Origin;
        public float Scale;
        public float Period;
        public float Phase;
        public float Travel;
        public float Load;
        public bool Shielded;
        public BossRoute Route;
        public float RamStep;
        public BossEntrance Entrance;
        public CoreBeat Heartbeat;

        internal readonly float CoreAngle => Phase * math.PI * 2f;

        internal readonly void Pose(DynamicBuffer<BossJoint> joints)
        {
            var angle = Phase * 2f * math.PI;
            var orbit = Orbit(angle);
            ref var root = ref joints.ElementAt(0);
            root.Position = Origin + Scale * orbit;
            for (var i = 1; i < joints.Length; i++)
            {
                ref var joint = ref joints.ElementAt(i);
                if (joint.StepGroup != 0)
                {
                    Plant(joints, ref joint, orbit);
                    continue;
                }

                var parent = joints[joint.Parent];
                joint.Turn = parent.Turn + joint.Swing * math.sin(2f * angle - joint.Lag);
                joint.Position = parent.Position + math.mul(float2x2.Rotate(joint.Turn), joint.Offset) * Scale;
            }
        }

        private readonly float2 Orbit(float angle)
        {
            return new float2(Travel * math.sin(angle), 6f * math.cos(2f * angle));
        }

        private readonly void Plant(DynamicBuffer<BossJoint> joints, ref BossJoint foot, float2 orbit)
        {
            ref var knee = ref joints.ElementAt(foot.Parent);
            var hip = joints[knee.Parent];
            // Hold the foot at the midpoint of the body's stride, then lift and reach for the next one.
            var offset = foot.StepGroup > 0 ? 0f : 0.5f;
            var clock = Phase * 4f + offset;
            var beat = math.floor(clock + 0.25f);
            var swing = math.smoothstep(0.25f, 0.75f, clock - beat);
            var angle = (beat - offset) * (math.PI * 0.5f);
            var anchor = math.lerp(Orbit(angle), Orbit(angle + math.PI * 0.5f), swing);
            if (Entrance.Kind == EntranceKind.Walk && Scale > 0f)
            {
                // Pin each foot at its own stride height while the hip continues to descend.
                var start = 1f + (beat - offset) * 0.25f;
                var planted = math.lerp(Entrance.WalkHeight(start), Entrance.WalkHeight(start + 0.25f), swing);
                var land = math.smoothstep(.875f, 1f, Entrance.Progress);
                anchor.y += (planted - Entrance.WalkHeight(Entrance.Progress)) * (1f - land) / Scale;
            }

            foot.Lift = 4f * swing * (1f - swing);
            var rest = knee.Offset + foot.Offset;
            var reach = rest + anchor - orbit - 32f * foot.Lift * math.normalize(rest);
            Bend(hip.Position, reach, ref knee, ref foot);
        }

        private readonly void Bend(float2 pivot, float2 reach, ref BossJoint knee, ref BossJoint foot)
        {
            // Intersect the two link circles on the same side as the authored knee.
            var a = math.length(knee.Offset);
            var b = math.length(foot.Offset);
            var distance = math.clamp(math.length(reach), math.abs(a - b) + 0.001f, a + b);
            var axis = math.normalizesafe(reach, math.normalize(knee.Offset));
            var normal = new float2(-axis.y, axis.x);
            var along = (a * a - b * b + distance * distance) / (2f * distance);
            var height = math.sqrt(math.max(0f, a * a - along * along));
            var side = math.sign(knee.Offset.y * foot.Offset.x - knee.Offset.x * foot.Offset.y);
            var upper = along * axis + side * height * normal;
            var lower = axis * distance - upper;
            knee.Position = pivot + Scale * upper;
            foot.Position = knee.Position + Scale * lower;
            knee.Turn = math.atan2(upper.y, upper.x) - math.atan2(knee.Offset.y, knee.Offset.x);
            foot.Turn = math.atan2(lower.y, lower.x) - math.atan2(foot.Offset.y, foot.Offset.x);
        }
    }
}
