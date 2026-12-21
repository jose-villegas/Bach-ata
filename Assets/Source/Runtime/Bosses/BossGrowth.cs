using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal partial struct BossGenerator
    {
        private bool Grow(uint seed, in BossSettings settings, bool major)
        {
            var random = new Random(math.hash(new uint2(seed, 81)) | 1u);
            var accent = BossPlan.Accent(settings.Bias, ref random);
            for (var attempt = 0; attempt < 32; attempt++)
            {
                joints.ResizeUninitialized(1);
                joints.ElementAt(0).Position = float2.zero;
                pair = 0;
                var plan = BossPlan.Resolve(settings.Bias, accent, ref random, major);
                var single = plan.Axis == BossTrait.Comet || (plan.Pairs == 3 && random.NextBool());
                Backbone(plan, single, ref random);
                var start = joints.Length;
                if (plan.Axis == BossTrait.Halo)
                {
                    Ring(ref random);
                }

                GrowSide(plan, single, ref random);
                Reflect(start);
                if (Fits(settings))
                {
                    return true;
                }
            }

            // Exhausted the search budget: drop ornaments and spread three pairs in clear lanes.
            SimpleBranches(ref random);
            return false;
        }

        private void SimpleBranches(ref Random random)
        {
            joints.ResizeUninitialized(1);
            joints.ElementAt(0).Position = float2.zero;
            joints.ElementAt(0).Trait = BossTrait.Branch;
            for (var i = 0; i < 3; i++)
            {
                pair = i + 1;
                var point = new float2(80 + 80 * i, random.NextFloat(-154f, 108f));
                var parent = GrowLink(0, point * 0.5f, 0.03f, i, BossRole.Frame, 1f);
                GrowLink(parent, point, 0.05f, i + 1, i == 0 ? guard : i == 1 ? gun : BossRole.Drive, 1f);
            }

            Reflect(1);
        }

        private void GrowSide(in BossPlan plan, bool single, ref Random random)
        {
            var pairs = plan.Pairs;
            var shift = random.NextInt(pairs);
            var reach = random.NextFloat(pairs == 4 || single ? 219f : 176f, 254f);
            // Leave room between the core and the inner pair for the rear socket's swing.
            var inner = single ? 112f : 68f;
            var centre = random.NextFloat(-86f, 36f);
            var height = random.NextFloat(81f, 162f);
            var branching = random.NextFloat(-88f, 70f);
            for (var i = 0; i < pairs; i++)
            {
                pair = i + 1;
                var x = math.lerp(inner, reach, (float)i / (pairs - 1)) + random.NextFloat(-12f, 12f);
                var trait = plan.Pair(i);
                var y = Elevation(trait, i, single, centre, height, ref random);
                var role = ((i + shift) % pairs) switch
                {
                    0 => guard,
                    1 => BossRole.Drive,
                    2 => gun,
                    _ => paired ? payload : gun,
                };
                var target = new float2(x, y);
                if (trait == BossTrait.Spider)
                {
                    Leg(target, i, role, ref random);
                    continue;
                }

                var parent = trait is BossTrait.Carrier or BossTrait.Octopus ? 0 : ChooseParent(target, trait, branching, ref random);
                Branch(parent, target, role, trait, ref random);
            }
        }

        private static float Elevation(BossTrait trait, int lane, bool single, float centre, float height, ref Random random)
        {
            return trait switch
            {
                BossTrait.Wing => random.NextFloat(24f, 112f),
                BossTrait.Pincer => random.NextFloat(-190f, -122f),
                BossTrait.Octopus => random.NextFloat(-214f, -182f) + lane * (31f + 15f * lane),
                BossTrait.Spider => lane switch
                {
                    0 => random.NextFloat(-205f, -164f),
                    1 => random.NextFloat(115f, 141f),
                    2 => random.NextFloat(-62f, -33f),
                    _ => random.NextFloat(31f, 59f),
                },
                _ when lane == 0 && single => random.NextFloat(-172f, -72f),
                _ => random.NextFloat(math.max(-189f, centre - height), math.min(134f, centre + height)),
            };
        }

        private int ChooseParent(float2 target, BossTrait trait, float branching, ref Random random)
        {
            // A seed can favour a common shoulder or many independent roots along the spine.
            var best = float.MaxValue;
            var parent = 0;
            var minimum = trait == BossTrait.Pincer ? 115f : 68f;
            for (var i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                // Never branch off a foot solved by IK, the sweeping tail or a destructible socket.
                if (i != 0 && (joint.Role != BossRole.Frame || joint.Trait is BossTrait.Spider or BossTrait.Comet))
                {
                    continue;
                }

                var distance = math.distance(joint.Position, target);
                if (target.x < joint.Position.x + 28f || distance < minimum)
                {
                    continue;
                }

                var cost = distance + random.NextFloat(0f, 71f) + (joint.Position.x > 0f ? branching : 0f);
                if (cost < best)
                {
                    best = cost;
                    parent = i;
                }
            }

            return parent;
        }

        private void Branch(int parent, float2 target, BossRole role, BossTrait trait, ref Random random)
        {
            var origin = joints[parent].Position;
            var offset = target - origin;
            var normal = math.normalizesafe(new float2(-offset.y, offset.x));
            var count = trait is BossTrait.Octopus or BossTrait.Pincer ? random.NextInt(5, 9) :
                math.clamp((int)math.round(math.length(offset) / random.NextFloat(39f, 84f)), 2, 6);
            var bow = trait switch
            {
                BossTrait.Pincer => random.NextFloat(81f, 114f),
                BossTrait.Wing => random.NextFloat(22f, 48f),
                BossTrait.Carrier => random.NextFloat(-15f, 15f),
                _ => random.NextFloat(-0.4f, 0.4f) * math.min(158f, math.length(offset)),
            };
            var lag = joints[parent].Lag + random.NextFloat(0f, 2f);
            var swing = trait == BossTrait.Carrier ? 0.04f : random.NextFloat(0.08f, 0.22f);
            var width = random.NextFloat(0.65f, 1.45f);
            var split = random.NextInt(1, count);
            var frond = trait == BossTrait.Spine || random.NextInt(3) == 0;
            for (var i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var bend = trait == BossTrait.Octopus ? math.sin(2f * math.PI * t) * (10f + t * 9f) : 4f * t * (1f - t) * bow;
                var point = origin + offset * t + normal * bend;
                parent = GrowLink(parent, point, swing * (0.3f + t), lag + 1.25f * i,
                    i == count ? role : BossRole.Frame, Taper(trait, width, t), trait);
                if (trait == BossTrait.Carrier && i != count)
                {
                    joints.ElementAt(parent).Brace = stern;
                }

                if (frond && i == split)
                {
                    Frond(parent, bow < 0f ? -normal : normal, ref random);
                }
            }
        }

        private static float Taper(BossTrait trait, float width, float t)
        {
            return trait switch
            {
                BossTrait.Pincer => 44f - 22f * t,
                BossTrait.Wing => 24f + 12f * width,
                BossTrait.Octopus => 1.18f - 0.73f * t,
                _ => width * (1f - 0.32f * t),
            };
        }

        private void Frond(int parent, float2 direction, ref Random random)
        {
            var count = random.NextInt(1, 5);
            var bend = random.NextFloat(-0.74f, 0.74f);
            var lag = joints[parent].Lag;
            for (var i = 0; i < count; i++)
            {
                var tip = joints[parent].Position + direction * (39f - i * 4f);
                if (tip.x < 38f || tip.x > 264f || tip.y < -211f || tip.y > 152f)
                {
                    break;
                }

                parent = GrowLink(parent, tip, 0.24f, lag + i + 1f, BossRole.Frame, 0.72f - i * 0.13f);
                direction = math.mul(float2x2.Rotate(bend), direction);
            }
        }

        private void Reflect(int start)
        {
            var count = joints.Length - start;
            for (var i = 0; i < count; i++)
            {
                var joint = joints[start + i];
                joint.Parent += joint.Parent >= start ? count : 0;
                joint.Brace += joint.Brace >= start ? count : 0;
                joint.Offset.x *= -1f;
                joint.Swing *= -1f;
                joint.Fin *= -1f;
                joint.StepGroup *= -1;
                joints.Add(joint);
            }
        }

        private bool Fits(in BossSettings settings)
        {
            // Use the larger socket in either objective, including the gun behind each pod.
            var radius = math.max(settings.Drive.Radius, math.max(settings.Projector.Radius, settings.Aimed.Radius));
            radius = math.max(radius, math.max(settings.Brood.Radius, math.max(settings.Fan.Radius, settings.Spiral.Radius)));
            var sockets = new FixedList64Bytes<int> { 0 };
            for (var i = 1; i < joints.Length; i++)
            {
                if (joints[i].Role != BossRole.Frame)
                {
                    sockets.Add(i);
                }
            }

            var pose = new BossBody { Scale = 1f, Travel = settings.Travel };
            var previous = 0;
            var clear = 0;
            var rear = joints[sockets[1]].Offset.x == 0f;
            var exposed = 0;
            for (var frame = 0; frame < 32; frame++)
            {
                pose.Phase = frame / 32f;
                pose.Pose(joints);
                var open = FiringLanes(sockets, radius, settings.Core.Radius);
                if ((open & 1) == 0)
                {
                    return false;
                }

                // Require consecutive samples so a one-frame gap cannot qualify a socket.
                clear |= open & previous;
                exposed += (open >> 1) & 1;
                previous = open;
            }

            // A rear socket has to swing past the core long enough to track it.
            return clear == (1 << sockets.Length) - 1 && (!rear || exposed >= 10);
        }

        private int FiringLanes(in FixedList64Bytes<int> sockets, float radius, float core)
        {
            foreach (var joint in joints)
            {
                var margin = joint.Parent < 0 ? core : joint.Role == BossRole.Frame ? 0f : radius;
                var point = joint.Position;
                if (math.abs(point.x) + margin > 315f || point.y + margin > 183f || point.y - margin < -252f)
                {
                    return 0;
                }
            }

            var blocked = 0;
            for (var i = 1; i < sockets.Length; i++)
            {
                var point = joints[sockets[i]].Position;
                for (var j = 0; j < i; j++)
                {
                    var other = joints[sockets[j]].Position;
                    var size = j == 0 ? core : radius;
                    if (math.distance(point, other) < radius + size + 12f)
                    {
                        return 0;
                    }

                    var higher = point.y > other.y;
                    if (math.abs(point.x - other.x) < (higher ? size : radius) + 13f)
                    {
                        blocked |= 1 << (higher ? i : j);
                    }
                }
            }

            return ((1 << sockets.Length) - 1) & ~blocked;
        }
    }
}
