using BachAta.Combat;
using BachAta.Effects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [System.Serializable]
    internal struct BreakupSettings
    {
        public float LinkDelay;
        public float FallSeconds;
        public float Gravity;
        public float TravelDrag;
        public float Spread;
        public float Spin;
        public float FinalScale;
        public float ScarLife;
        public float MajorScarLife;
        public int Blasts;
        public float BurstInterval;
        public float BurstSeconds;
        public float BurstRadius;
        public float BurstSpread;
        public float BurstShake;
    }

    internal struct BossTrail : IComponentData
    {
        internal BlobAssetReference<ScarShape> Stroke;
    }

    internal struct BossDebris : IComponentData
    {
        internal Entity Source;
        internal uint Seed;
        internal float Scale;
        internal float ScarLife;
        internal Explosion Sparks;
    }

    [InternalBufferCapacity(0)]
    internal struct BossFragment : IBufferElementData
    {
        internal BossRole Role;
        internal PlateKind Kind;
        internal int Plate;
        internal float2 Position;
        internal float2 Size;
        internal float Angle;
        internal float2 Velocity;
        internal float Spin;
        internal float Age;
        internal float Life;
        internal float FinalScale;

        internal readonly float Shrink => math.lerp(1f, FinalScale, Progress);

        private readonly float Progress
        {
            get
            {
                var t = math.saturate(Age / Life);
                return t * (2f - t);
            }
        }

        internal void Place(in BossSpan span)
        {
            Position = span.Centre;
            Angle = math.atan2(span.Axis.y, span.Axis.x);
            Size = span.Size;
        }

        internal void Advance(float deltaTime, in BreakupSettings tuning)
        {
            var before = Progress;
            Age += deltaTime;
            var after = Progress;
            var elapsed = (after - before) * Life;
            // Drag grows linearly along the arc. Its average over the step keeps the launch
            // speed intact and the landing point independent of the fixed timestep.
            var travel = elapsed * (1f - math.saturate(tuning.TravelDrag) * (before + after) * .5f);
            Position += Velocity * travel;
            Position.y -= .5f * tuning.Gravity * travel * travel;
            Velocity.y -= tuning.Gravity * travel;
            Angle += Spin * elapsed;
        }
    }

    [InternalBufferCapacity(0)]
    internal struct BossBlast : IBufferElementData
    {
        internal const int Limit = 12;
        internal float2 Position;
        internal float Age;
        internal float Radius;
    }

    internal struct BossBreakup
    {
        internal DynamicBuffer<BossJoint> Joints;
        internal DynamicBuffer<BossPlate> Plates;
        internal BossBody Body;
        internal BossSettings Settings;
        private NativeArray<Branch> branches;
        private DynamicBuffer<BossFragment> pieces;
        private float finale;

        internal void Shed(EntityCommandBuffer commands, Entity root, ComponentLookup<Dead> dead,
            bool defeat, bool major, in Explosion sparks)
        {
            branches = new NativeArray<Branch>(Joints.Length, Allocator.Temp);
            Trace(dead, defeat);
            var wreck = commands.CreateEntity();
            commands.AddComponent(wreck, new BossDebris
            {
                Source = root, Seed = Body.Seed, Scale = Body.Scale, Sparks = sparks,
                ScarLife = major ? Settings.Breakup.MajorScarLife : Settings.Breakup.ScarLife,
            });
            pieces = commands.AddBuffer<BossFragment>(wreck);
            var blasts = commands.AddBuffer<BossBlast>(wreck);
            if (defeat && major)
            {
                finale = Detonate(blasts);
            }

            ReleasePlates();
            ReleaseModules();
            branches.Dispose();
        }

        // Parents and braces precede their children. A live socket wins a shared shoulder
        // even if several of its neighbours break in the same step.
        private void Trace(ComponentLookup<Dead> dead, bool defeat)
        {
            for (var i = Joints.Length - 1; i >= 0; i--)
            {
                var joint = Joints[i];
                var branch = branches[i];
                var broken = joint.Part != Entity.Null && dead.IsComponentEnabled(joint.Part);
                branch.Lost |= defeat || broken;
                branch.Needed |= !defeat && (i == 0 || (joint.Part != Entity.Null && !broken));
                branches[i] = branch;
                Visit(joint.Parent, branch);
                Visit(joint.Brace, branch);
            }

            // Decorative fronds have no socket of their own and follow their attachment.
            for (var i = 1; i < Joints.Length; i++)
            {
                var branch = branches[i];
                var joint = Joints[i];
                branch.Lost |= branches[joint.Parent].Falls || (joint.Brace >= 0 && branches[joint.Brace].Falls);
                branches[i] = branch;
            }
        }

        private void Visit(int index, Branch child)
        {
            if (index >= 0)
            {
                var branch = branches[index];
                branch.Lost |= child.Lost;
                branch.Needed |= child.Needed;
                branches[index] = branch;
            }
        }

        private void ReleasePlates()
        {
            for (var i = Joints.Length - 1; i > 0; i--)
            {
                var joint = Joints[i];
                if (branches[i].Falls && !joint.Detached)
                {
                    var depth = branches[i].Depth + 1;
                    DelaySupport(joint.Parent, depth);
                    DelaySupport(joint.Brace, depth);
                }
            }

            for (var i = 0; i < Plates.Length; i++)
            {
                var plate = Plates[i];
                var branch = branches[plate.To];
                if (branch.Falls && plate.Visible(Joints[plate.To]))
                {
                    var piece = new BossFragment { Kind = plate.Kind, Plate = i };
                    piece.Place(plate.Pose(Joints, Body.Scale));
                    var delay = (branch.Depth + 1) * Settings.Breakup.LinkDelay;
                    Launch(piece, plate.To == 0 ? math.max(delay, finale) : delay, (uint)i);
                }
            }
        }

        private void DelaySupport(int index, int depth)
        {
            if (index >= 0)
            {
                var support = branches[index];
                support.Depth = math.max(support.Depth, depth);
                branches[index] = support;
            }
        }

        private void ReleaseModules()
        {
            for (var i = 0; i < Joints.Length; i++)
            {
                ref var joint = ref Joints.ElementAt(i);
                if (!branches[i].Falls || joint.Detached)
                {
                    continue;
                }

                joint.Detached = true;
                if (joint.Part != Entity.Null)
                {
                    var mirror = joint.Offset.x < 0f ? -1f : 1f;
                    var piece = new BossFragment
                    {
                        Role = joint.Role, Plate = -1, Position = joint.Position,
                        Angle = i == 0 ? Body.CoreAngle : joint.Turn + math.atan2(joint.Offset.y, joint.Offset.x),
                        Size = new float2(1f, mirror) * (Settings.Module(joint.Role).Radius * Body.Scale * 2f),
                    };
                    if (joint.Role == BossRole.Core)
                    {
                        piece.Size *= Body.Heartbeat.Scale;
                    }

                    Launch(piece, i == 0 ? finale : 0f, (uint)(i + Plates.Length));
                }
            }
        }

        private void Launch(BossFragment piece, float delay, uint index)
        {
            var tuning = Settings.Breakup;
            var random = new Random(math.hash(new uint3(Body.Seed, 317u, index)) | 1u);
            var direction = math.normalizesafe(piece.Position - Joints[0].Position);
            var scatter = random.NextFloat2(new float2(-.52f, -.3f), new float2(.52f, .65f));
            piece.Velocity = (direction * .65f + scatter) * tuning.Spread;
            piece.Spin = random.NextFloat(-1f, 1f) * tuning.Spin;
            piece.Age = delay > 0f ? -delay - random.NextFloat(0f, .55f) * math.max(0f, tuning.LinkDelay) : 0f;
            piece.Life = math.max(.01f, random.NextFloat(.82f, 1.15f) * tuning.FallSeconds);
            piece.FinalScale = math.saturate(tuning.FinalScale);
            pieces.Add(piece);
        }

        private float Detonate(DynamicBuffer<BossBlast> blasts)
        {
            var tuning = Settings.Breakup;
            var count = math.clamp(tuning.Blasts, 0, BossBlast.Limit);
            var random = new Random(math.hash(new uint2(Body.Seed, 319u)) | 1u);
            var delay = 0f;
            var angle = random.NextFloat(0f, math.PI * 2f);
            for (var i = 0; i < count; i++)
            {
                var last = i == count - 1;
                angle += random.NextFloat(.5f, 1.5f) * math.PI;
                math.sincos(angle, out var sin, out var cos);
                var distance = last ? 0f : tuning.BurstSpread * random.NextFloat(.48f, 1f);
                delay += math.max(.01f, tuning.BurstInterval) * random.NextFloat(.65f, 1.35f);
                blasts.Add(new BossBlast
                {
                    Position = Joints[0].Position + new float2(cos, sin) * distance,
                    Age = -delay, Radius = tuning.BurstRadius * (last ? 1.65f : random.NextFloat(.72f, 1.15f)),
                });
            }

            return delay;
        }

        private struct Branch
        {
            internal bool Lost;
            internal bool Needed;
            internal int Depth;

            internal readonly bool Falls => Lost && !Needed;
        }
    }
}
