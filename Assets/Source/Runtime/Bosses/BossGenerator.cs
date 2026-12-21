using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // Rest lengths are in a 640-wide design space. Geometry uses an independent stream
    // so changing objective or replacing a pod with its gun never rerolls the skeleton.
    internal partial struct BossGenerator
    {
        private DynamicBuffer<BossJoint> joints;
        private BossRole guard;
        private BossRole gun;
        private BossRole payload;
        private bool paired;
        private int stern;
        private int pair;

        internal static BossBody Build(uint seed, BossGoal goal, float2 halfExtents, in BossSettings settings,
            DynamicBuffer<BossJoint> joints, bool major = false)
        {
            var random = new Random(math.hash(new uint2(seed, 1)) | 1u);
            var gun = random.NextBool() ? BossRole.Spiral : BossRole.Fan;
            var builder = new BossGenerator
            {
                joints = joints,
                guard = goal == BossGoal.Core ? BossRole.Projector : BossRole.Aimed,
                gun = gun,
                payload = settings.Swarm.Enabled ? BossRole.Brood : gun,
                paired = major || random.NextFloat() < settings.Swarm.PairChance,
            };
            joints.Clear();
            joints.Add(new BossJoint
            {
                Parent = -1, Brace = -1, Role = goal == BossGoal.Core ? BossRole.Core : BossRole.Frame,
            });
            var body = new BossBody
            {
                Seed = seed,
                Fallback = !builder.Grow(seed, settings, major),
                Origin = new float2(0f, halfExtents.y * 0.44f),
                Scale = math.min(halfExtents.x / 320f, halfExtents.y / 600f),
                Period = math.max(1f, settings.Period),
                Travel = settings.Travel,
                Shielded = goal == BossGoal.Core,
            };
            body.Pose(joints);
            return body;
        }

        private void Backbone(in BossPlan plan, bool single, ref Random random)
        {
            var axis = plan.Axis;
            joints.ElementAt(0).Trait = axis;
            if (axis == BossTrait.Comet)
            {
                Tail(ref random);
                return;
            }

            var braced = axis is BossTrait.Halo or BossTrait.Carrier;
            var upper = braced || single ? 1 : random.NextInt(axis == BossTrait.Spine ? 1 : 0, 3);
            var lower = axis == BossTrait.Halo ? 1 : random.NextInt(axis == BossTrait.Spine ? 2 : 0, 4);
            var spacing = axis == BossTrait.Halo ? 74f : random.NextFloat(49f, 62f);
            stern = SpineChain(spacing, upper, axis);
            SpineChain(-spacing, lower, axis);
            if (single)
            {
                GrowLink(stern, new float2(0, 146), 0.85f, 0f, payload, 0f, axis);
            }
        }

        private int SpineChain(float step, int count, BossTrait trait)
        {
            var parent = 0;
            for (var i = 1; i <= count; i++)
            {
                parent = GrowLink(parent, new float2(0, i * step), 0f, 0f, BossRole.Frame, 0f, trait);
            }

            return parent;
        }

        private void Tail(ref Random random)
        {
            var count = random.NextInt(3, 6);
            var parent = 0;
            for (var i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var fin = (i % 2 == 0 ? 1f : -1f) * (47f - 18f * t);
                parent = GrowLink(parent, new float2(0f, 151f * t), 1.65f / count, 3.1f * t,
                    i == count ? payload : BossRole.Frame, fin, BossTrait.Comet);
            }
        }

        private void Ring(ref Random random)
        {
            var width = random.NextFloat(62f, 88f);
            var upper = GrowLink(0, new float2(width, 37f), 0.14f, 0f, BossRole.Frame, 1f, BossTrait.Halo);
            var lower = GrowLink(upper, new float2(width, -37f), 0.1f, 1.2f, BossRole.Frame, 1f, BossTrait.Halo);
            joints.ElementAt(upper).Brace = stern;
            joints.ElementAt(lower).Brace = stern + 1;
        }

        private void Leg(float2 target, int lane, BossRole role, ref Random random)
        {
            // Reserve enough bend for the foot to stay planted through the body's stride.
            var axis = math.normalize(target);
            var pivot = axis * 38f;
            var normal = new float2(-axis.y, axis.x) * (target.y > 0f ? 1f : -1f);
            var bend = math.sqrt(18f * math.distance(target, pivot) + 360f) + random.NextFloat(6f, 23f);
            var hinge = lane < 2 ? math.lerp(pivot, target, 0.82f) - normal * bend
                : math.lerp(pivot, target, 0.72f) + normal * bend;
            var hip = GrowLink(0, pivot, 0f, 0f, BossRole.Frame, 1f, BossTrait.Spider);
            var knee = GrowLink(hip, hinge, 0f, 0f, BossRole.Frame, 1f, BossTrait.Spider);
            var toe = GrowLink(knee, target, 0f, 0f, role, 1f, BossTrait.Spider);
            joints.ElementAt(toe).StepGroup = lane % 2 == 0 ? 1 : -1;
        }

        private int GrowLink(int parent, float2 position, float swing, float lag, BossRole role, float fin,
            BossTrait trait = BossTrait.Branch)
        {
            // Until the first pose the joint buffer doubles as the tree of rest positions.
            var offset = position - joints[parent].Position;
            var index = joints.Length;
            joints.Add(new BossJoint
            {
                Parent = parent, Brace = -1, Position = position, Offset = offset, Pair = pair,
                Swing = swing, Lag = lag, Role = role, Fin = fin, Trait = trait,
            });
            return index;
        }
    }
}
