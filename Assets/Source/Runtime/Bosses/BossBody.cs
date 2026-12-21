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

    internal enum BossFamily : byte
    {
        Halo,
        Spine,
        Pincer,
        Comet,
        Wing,
        Carrier,
    }

    internal struct BossPart : IComponentData
    {
        public BossRole Role;
    }

    // Mechanical joints survive the module mounted on them. Only modules have colliders.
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
        public BossRole Role;
        public Entity Part;
        public float2 Position;
        public float Turn;
    }

    internal struct BossBody : IComponentData
    {
        public uint Seed;
        public BossFamily Family;
        public float2 Origin;
        public float Scale;
        public float Period;
        public float Phase;
        public float Travel;
        public float Load;
        public bool Shielded;

        internal readonly void Pose(DynamicBuffer<BossJoint> joints)
        {
            var angle = Phase * 2f * math.PI;
            ref var root = ref joints.ElementAt(0);
            root.Position = Origin + Scale * new float2(Travel * math.sin(angle), 6f * math.cos(2f * angle));
            for (var i = 1; i < joints.Length; i++)
            {
                ref var joint = ref joints.ElementAt(i);
                var parent = joints[joint.Parent];
                joint.Turn = parent.Turn + joint.Swing * math.sin(2f * angle - joint.Lag);
                joint.Position = parent.Position + math.mul(float2x2.Rotate(joint.Turn), joint.Offset) * Scale;
            }
        }
    }
}
