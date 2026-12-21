using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // Rest lengths are in a 640-wide design space. A seed chooses the frame, sockets and motion;
    // changing the objective swaps the payloads without rerolling the skeleton.
    internal partial struct BossGenerator
    {
        private DynamicBuffer<BossJoint> joints;
        private BossRole guard;
        private BossRole gun;
        private BossRole payload;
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
            var family = FamilyFor(seed, settings.Sequence);
            builder.payload = settings.Swarm.Enabled ? BossRole.Brood : builder.gun;
            joints.Clear();
            builder.Add(-1, 0, 0, 0, 0, goal == BossGoal.Core ? BossRole.Core : BossRole.Frame);
            if (family == BossFamily.Creature && !builder.Grow(seed, settings))
            {
                // Keep practice playable if custom module sizes rule out every sampled tree.
                family = BossFamily.Carrier;
            }

            // Templates with separate guns can always equip their brood sockets.
            var spareGuns = family is BossFamily.Comet or BossFamily.Octopus or BossFamily.Spider or BossFamily.Creature ||
                (family == BossFamily.Carrier && builder.fork);
            if (!spareGuns && random.NextFloat() >= settings.Swarm.PairChance)
            {
                builder.payload = builder.gun;
            }

            var offset = family == BossFamily.Creature ? float2.zero : builder.Assemble(family);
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

        private static BossFamily FamilyFor(uint seed, BossSequence sequence)
        {
            // Preserve the original seeds through Carrier 24. The longer cycle starts at Halo 19.
            const uint first = 19;
            const uint original = (uint)BossFamily.Carrier + 1;
            const uint expanded = (uint)BossFamily.Spider + 1;
            if (sequence == BossSequence.Creatures || (sequence == BossSequence.TourThenCreatures && seed >= first + expanded))
            {
                return BossFamily.Creature;
            }

            return (BossFamily)(seed < first ? (seed % original + original - 1) % original : (seed - first) % expanded);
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
                case BossFamily.Carrier:
                    Carrier();
                    return new float2(0f, -88f);
                case BossFamily.Octopus:
                    Octopus();
                    return new float2(0f, 12f);
                default:
                    Spider();
                    return new float2(0f, -34f);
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

                var role = k % 3 == 0 ? guard : k < 3 ? BossRole.Drive : payload;
                var reach = 154f - radius;
                Add(hub, reach * math.cos(a + twist), reach * math.sin(a + twist), 0.19f, 1.1f, role);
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
                Add(jaw, s * 50, -34, s * 0.2f, 1, payload);
            }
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
                Add(claw, -s * 18, 30, s * 0.36f, 1.3f, payload);
                Add(shoulder, s * 66, 47, s * 0.12f, 0, BossRole.Drive);
            }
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
                Add(mount, s * 41, 64, s * 0.21f, 3, mount == 0 ? guard : payload);
            }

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

                Add(wing, s * 34, -66, s * 0.22f, 3, payload);
                Add(wing, s * 68, 34, s * 0.18f, 3, BossRole.Drive);
                Add(0, s * 68, -84, s * 0.13f, 0, guard);
            }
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
                Add(pod, -s * 16, -63, s * 0.23f, 2, payload);
                Add(stern, s * 52, 32, s * 0.19f, 2, BossRole.Drive);
                var flank = Add(0, s * 83, 48, s * 0.1f, 0.6f, fin: s * 25);
                Add(flank, s * 26, 71, s * 0.23f, 0.95f, guard);
                if (fork)
                {
                    Add(flank, s * 10, -76, s * 0.18f, 1, gun == BossRole.Fan ? BossRole.Spiral : BossRole.Fan);
                }
            }
        }

        private void Octopus()
        {
            var hood = Add(0, 0, 137 + span * 18, 0, 0);
            for (var s = -1; s <= 1; s += 2)
            {
                Add(hood, s * 86, -60, s * 0.1f, 0.5f, BossRole.Drive);
                Tentacle(s, 0, gun);
                Tentacle(s, 1, payload);
                Tentacle(s, 2, guard);
                Hook(s);
            }
        }

        private void Tentacle(int side, int lane, BossRole tip)
        {
            var root = new float2(22 + 24 * lane, -71 + 15 * lane);
            var end = new float2(64 + (75 + 7 * span) * lane, -211 - 26 * span + lane * (45 + 9 * lane));
            var normal = math.normalize(new float2(root.y - end.y, end.x - root.x));
            var lag = lane * 0.9f;
            var link = Add(0, side * root.x, root.y, side * 0.1f, lag, fin: side);
            var previous = root;
            var count = segments + 1;
            for (var i = 1; i <= count; i++)
            {
                // Sample a shallow S at rest. Lag the bend by distance so the wave reaches the tip last.
                var t = (float)i / count;
                var point = math.lerp(root, end, t) + normal * ((10 + 7 * curl) * math.sin(t * 2f * math.PI));
                var delta = point - previous;
                link = Add(link, side * delta.x, delta.y, side * (0.1f + 0.23f * t), lag + t * 5.1f,
                    i == count ? tip : BossRole.Frame, side * (1f - 0.52f * t));
                previous = point;
            }
        }

        private void Hook(int side)
        {
            var link = Add(0, side * 85, 16, side * 0.1f, 2.8f, fin: side);
            var count = segments + 5;
            var length = (262 + 34 * span) / count;
            for (var i = 0; i < count; i++)
            {
                var t = (i + 0.5f) / count;
                var angle = -0.27f + (4.5f + curl * 0.9f) * t * t;
                link = Add(link, side * length * math.cos(angle), length * math.sin(angle),
                    side * (0.08f + 0.25f * t), 2.8f + 7f * t, fin: side * (1f - 0.76f * t));
            }
        }

        private void Spider()
        {
            // Swing the rear socket into the lane between the core and an opening fang.
            var abdomen = Add(0, 0, 104 + 10 * span, 0.19f, 0.12f);
            Add(abdomen, 0, 52, 0.37f, 0.12f, payload);
            for (var s = -1; s <= 1; s += 2)
            {
                Add(0, s * 72, -87, s * 0.19f, 0, gun);
                Leg(s, 1, BossRole.Frame);
                Leg(s, 1, BossRole.Drive);
                Leg(s, -1, guard);
                Leg(s, -1, BossRole.Frame);
            }
        }

        private void Leg(int side, int direction, BossRole tip)
        {
            var claw = tip == BossRole.Frame;
            var hip = claw ? new float2(42, 37) : new float2(62, 12);
            var knee = claw ? new float2(130 + span * 18, 127 + curl * 18) : new float2(170 + span * 18, 78 + curl * 9);
            var foot = claw ? new float2(111 + span * 24, 188 + curl * 16) : new float2(241 + span * 20, 32 + curl * 10);
            var baseJoint = Add(0, side * hip.x, direction * hip.y, 0, 0, fin: side);
            var hinge = Add(baseJoint, side * (knee.x - hip.x), direction * (knee.y - hip.y), 0, 0, fin: side);
            var toe = Add(hinge, side * (foot.x - knee.x), direction * (foot.y - knee.y), 0, 0, tip, side);
            // Adjacent feet and their opposite numbers alternate, keeping four legs planted.
            joints.ElementAt(toe).StepGroup = side * direction * (claw ? 1 : -1);
        }
    }
}
