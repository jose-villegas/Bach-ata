using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // Rest lengths are in a 640-wide design space. A seed chooses the frame, sockets and motion;
    // changing the objective swaps the payloads without rerolling the skeleton.
    internal struct BossGenerator
    {
        private DynamicBuffer<BossJoint> joints;
        private BossRole guard;
        private BossRole gun;
        private int segments;
        private float span;
        private float curl;
        private bool fork;

        internal static BossBody Build(uint seed, BossGoal goal, float2 halfExtents, in BossSettings settings, DynamicBuffer<BossJoint> joints)
        {
            var random = new Random(math.hash(new uint2(seed, 1)) | 1u);
            var builder = new BossGenerator
            {
                joints = joints,
                guard = goal == BossGoal.Core ? BossRole.Projector : BossRole.Aimed,
                gun = random.NextBool() ? BossRole.Spiral : BossRole.Fan,
                segments = random.NextInt(2, 5),
                span = random.NextFloat(),
                curl = random.NextFloat(),
                fork = random.NextBool(),
            };
            joints.Clear();
            builder.Add(-1, 0, 0, 0, 0, goal == BossGoal.Core ? BossRole.Core : BossRole.Frame);
            var family = (BossFamily)((seed % 6u + 5u) % 6u);
            var offset = builder.Assemble(family);
            var scale = math.min(halfExtents.x / 320f, halfExtents.y / 600f);
            var body = new BossBody
            {
                Family = family,
                Seed = seed,
                Origin = new float2(0f, halfExtents.y * 0.44f) + offset * scale,
                Scale = scale,
                Period = math.max(1f, settings.Period),
                Travel = settings.Travel,
                Shielded = goal == BossGoal.Core,
            };
            body.Pose(joints);
            return body;
        }

        private float2 Assemble(BossFamily family)
        {
            switch (family)
            {
                case BossFamily.Halo:
                    Halo();
                    return float2.zero;
                case BossFamily.Spine:
                    Spine();
                    return new float2(0f, -100f);
                case BossFamily.Pincer:
                    Pincer();
                    return new float2(0f, 66f);
                case BossFamily.Comet:
                    return Comet();
                case BossFamily.Wing:
                    Wing();
                    return float2.zero;
                default:
                    Carrier();
                    return new float2(0f, -88f);
            }
        }

        private int Add(int parent, float x, float y, float swing, float lag, BossRole role = BossRole.Frame, float fin = 0f, int brace = -1)
        {
            joints.Add(new BossJoint
            {
                Parent = parent,
                Brace = brace,
                Offset = new float2(x, y),
                Swing = swing,
                Lag = lag,
                Role = role,
                Fin = fin,
            });
            return joints.Length - 1;
        }

        private void Brood(float x, float y)
        {
            var side = fork ? 1f : -1f;
            Add(0, side * x, y, side * 0.12f, 1f + curl, BossRole.Brood);
        }

        private void Halo()
        {
            var radius = 72f + span * 16f;
            var twist = (segments == 3 ? -1f : 1f) * (0.22f + curl * 0.38f);
            var previous = -1;
            for (var k = 0; k < 6; k++)
            {
                var a = k * math.PI / 3f;
                var hub = Add(0, radius * math.cos(a), radius * math.sin(a), 0.21f, 0, fin: 28f * math.sign(twist), brace: previous);
                previous = hub;
                if (fork)
                {
                    Add(hub, 50 * math.cos(a - 1), 50 * math.sin(a - 1), 0.32f, 1.8f, fin: -18);
                }

                var role = k % 3 == 0 ? guard : k < 3 ? BossRole.Drive : gun;
                var reach = 154f - radius;
                Add(hub, reach * math.cos(a + twist), reach * math.sin(a + twist), 0.19f, 1.1f, role);
                if (k == (fork ? 0 : 3))
                {
                    // Follow the turning rim halfway between the projector and the lower gun.
                    var angle = a + 0.5f * twist + (fork ? -1f : 1f) * math.PI / 6f;
                    Add(hub, 155f * math.cos(angle) - radius * math.cos(a), 155f * math.sin(angle), 0.1f, 1.1f, BossRole.Brood);
                }
            }

            joints.ElementAt(1).Brace = previous;
        }

        private void Spine()
        {
            var back = 0;
            var ribs = segments + 2;
            for (var k = 0; k < ribs; k++)
            {
                back = Add(back, 0, k == 0 ? 62 : 150f / (ribs - 1), 0.2f, k * 1.35f);
                var width = (68f + 40f * span) * (1f - 0.5f * k / ribs);
                for (var s = -1; s <= 1; s += 2)
                {
                    var rib = Add(back, s * width, 17, s * 0.12f, k * 0.74f, fin: s * (25 - 2 * k));
                    if (k == (ribs - 1) / 2)
                    {
                        Add(rib, s * (192 - width), -15, s * 0.21f, 1.7f, guard);
                    }
                    else if (k == ribs - 1)
                    {
                        Add(rib, s * 30, -10, s * 0.16f, 2.4f, BossRole.Drive);
                    }
                }
            }

            for (var s = -1; s <= 1; s += 2)
            {
                var jaw = Add(0, s * (64 + curl * 25), 7, s * 0.12f, 0, fin: s * 31);
                Add(jaw, s * 50, -34, s * 0.2f, 1, gun);
            }

            Brood(56f, -77f);
        }

        private void Pincer()
        {
            var links = segments + 2;
            var reach = 126 + 16 * span;
            var sweep = 2.7f + 0.34f * curl;
            var step = 188 * math.sin(sweep / (2 * links));
            for (var s = -1; s <= 1; s += 2)
            {
                var shoulder = Add(0, s * reach, 6, s * 0.06f, 0, fin: s * 32);
                var claw = shoulder;
                for (var k = 1; k <= links; k++)
                {
                    var angle = (k - 0.5f) * sweep / links;
                    claw = Add(claw, s * step * math.cos(angle), -step * math.sin(angle), s * 0.13f, k * 1.24f, fin: s * (43 - 18 * k / links));
                }

                Add(shoulder, -s * 53, -66, s * 0.12f, 1, guard);
                Add(claw, -s * 18, 30, s * 0.36f, 1.3f, gun);
                Add(shoulder, s * 66, 47, s * 0.12f, 0, BossRole.Drive);
            }

            Brood(105f, 66f);
        }

        private float2 Comet()
        {
            var direction = fork ? 1 : -1;
            var count = segments + 4;
            var length = 335 + 36 * span;
            var height = 28 + 22 * curl;
            var tail = 0;
            var last = 0f;
            for (var k = 1; k <= count; k++)
            {
                var y = height * math.sin(2f * math.PI * k / count);
                tail = Add(tail, direction * length / count, y - last, direction * 0.12f, k * 1.4f, fin: (k % 2 == 0 ? 1 : -1) * (68 - 3 * k));
                last = y;
                if (k == 2 || k == count - 2)
                {
                    Add(tail, 0, k == 2 ? 82 : -82, 0.18f, k, BossRole.Drive);
                }
            }

            for (var s = -1; s <= 1; s += 2)
            {
                var mount = s == direction ? tail : 0;
                Add(mount, s * 56, -62, s * 0.19f, 2, mount == 0 ? gun : guard);
                Add(mount, s * 41, 64, s * 0.21f, 3, mount == 0 ? guard : gun);
            }

            Brood(84f, -94f);
            return new float2(-direction * length / 2, 0);
        }

        private void Wing()
        {
            var length = (154 + span * 22) / segments;
            for (var s = -1; s <= 1; s += 2)
            {
                var wing = 0;
                for (var k = 0; k < segments; k++)
                {
                    var angle = 0.36f + 0.14f * curl - 0.78f * k / (segments - 1);
                    wing = Add(wing, s * length * math.cos(angle), length * math.sin(angle), s * 0.54f / segments, 0.76f * (k + 1), fin: s * 36);
                }

                Add(wing, s * 34, -66, s * 0.22f, 3, gun);
                Add(wing, s * 68, 34, s * 0.18f, 3, BossRole.Drive);
                Add(0, s * 68, -84, s * 0.13f, 0, guard);
            }

            Brood(55f, -155f);
        }

        private void Carrier()
        {
            var stern = Add(0, 0, 184, 0, 0);
            var width = 168 + 36 * span;
            for (var s = -1; s <= 1; s += 2)
            {
                var bay = 0;
                for (var k = 1; k <= segments; k++)
                {
                    bay = Add(bay, s * width / segments, 168f / segments, s * 0.042f, k * 0.85f, fin: s * 27, brace: stern);
                }

                var pod = Add(bay, s * 32, -102 - 22 * curl, s * 0.12f, 1.2f, fin: s * 30);
                Add(pod, -s * 16, -63, s * 0.23f, 2, gun);
                Add(stern, s * 52, 32, s * 0.19f, 2, BossRole.Drive);
                var flank = Add(0, s * 83, 48, s * 0.1f, 0.6f, fin: s * 25);
                Add(flank, s * 26, 71, s * 0.23f, 0.95f, guard);
                if (fork)
                {
                    Add(flank, s * 10, -76, s * 0.18f, 1, gun == BossRole.Fan ? BossRole.Spiral : BossRole.Fan);
                }
            }

            Brood(56f, -95f);
        }
    }
}
