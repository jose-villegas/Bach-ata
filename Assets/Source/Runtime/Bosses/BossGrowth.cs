using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal partial struct BossGenerator
    {
        private bool Grow(uint seed, in BossSettings settings)
        {
            // Use a separate stream so switching objective or disabling brood never rerolls the body.
            var random = new Random(math.hash(new uint2(seed, 81)) | 1u);
            for (var attempt = 0; attempt < 24; attempt++)
            {
                joints.ResizeUninitialized(1);
                joints.ElementAt(0).Position = float2.zero;
                var pairs = random.NextInt(3, 5);
                var single = pairs == 3 && random.NextBool();
                var top = SpineChain(1, single ? 1 : random.NextInt(0, 3), ref random);
                SpineChain(-1, random.NextInt(0, 4), ref random);
                if (single)
                {
                    GrowLink(top, new float2(0, 146), 0.78f, 0f, payload, 0f);
                }

                var start = joints.Length;
                GrowSide(pairs, single, ref random);
                Reflect(start);
                if (Fits(settings))
                {
                    return true;
                }
            }

            joints.ResizeUninitialized(1);
            return false;
        }

        private int SpineChain(int direction, int count, ref Random random)
        {
            var parent = 0;
            var length = random.NextFloat(49f, 62f);
            for (var i = 1; i <= count; i++)
            {
                parent = GrowLink(parent, new float2(0, i * direction * length), 0f, 0f, BossRole.Frame, 0f);
            }

            return parent;
        }

        private void GrowSide(int pairs, bool single, ref Random random)
        {
            var shift = random.NextInt(pairs);
            var reach = random.NextFloat(pairs == 4 || single ? 219f : 176f, 254f);
            // Leave room between the core and the inner pair for the rear socket's swing.
            var inner = single ? 112f : 68f;
            var centre = random.NextFloat(-86f, 36f);
            var height = random.NextFloat(81f, 162f);
            var branching = random.NextFloat(-88f, 70f);
            for (var i = 0; i < pairs; i++)
            {
                var x = math.lerp(inner, reach, (float)i / (pairs - 1)) + random.NextFloat(-12f, 12f);
                var y = random.NextFloat(math.max(-189f, centre - height), math.min(134f, centre + height));
                if (i == 0 && (single || math.abs(y) < 70f))
                {
                    y = random.NextFloat(-172f, -72f);
                }

                var target = new float2(x, y);
                var parent = ChooseParent(target, branching, ref random);
                var role = ((i + shift) % pairs) switch
                {
                    0 => guard,
                    1 => BossRole.Drive,
                    2 => gun,
                    _ => payload,
                };
                Branch(parent, target, role, ref random);
            }
        }

        private int ChooseParent(float2 target, float branching, ref Random random)
        {
            // A seed can favour a common shoulder or many independent roots along the spine.
            var best = float.MaxValue;
            var parent = 0;
            for (var i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                var distance = math.distance(joint.Position, target);
                // The core sits on the root in one objective only. The root always carries branches.
                if ((i != 0 && joint.Role != BossRole.Frame) || target.x < joint.Position.x + 28f || distance < 68f)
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

        private void Branch(int parent, float2 target, BossRole role, ref Random random)
        {
            var origin = joints[parent].Position;
            var offset = target - origin;
            var normal = math.normalizesafe(new float2(-offset.y, offset.x));
            var count = math.clamp((int)math.round(math.length(offset) / random.NextFloat(39f, 84f)), 2, 6);
            var bow = random.NextFloat(-0.4f, 0.4f) * math.min(158f, math.length(offset));
            var lag = joints[parent].Lag + random.NextFloat(0f, 2f);
            var swing = random.NextFloat(0.08f, 0.22f);
            var width = random.NextFloat(0.65f, 1.45f);
            var split = random.NextInt(1, count);
            var frond = random.NextBool();
            for (var i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var point = origin + offset * t + normal * (4f * t * (1f - t) * bow);
                var end = i == count;
                parent = GrowLink(parent, point, swing * (0.3f + t), lag + 1.25f * i,
                    end ? role : BossRole.Frame, width * (1f - 0.32f * t));
                if (frond && i == split)
                {
                    Frond(parent, bow < 0f ? -normal : normal, ref random);
                }
            }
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

        private int GrowLink(int parent, float2 position, float swing, float lag, BossRole role, float fin)
        {
            // Until the first pose the joint buffer doubles as the tree of rest positions.
            var offset = position - joints[parent].Position;
            var index = Add(parent, offset.x, offset.y, swing, lag, role, fin);
            joints.ElementAt(index).Position = position;
            return index;
        }

        private void Reflect(int start)
        {
            var count = joints.Length - start;
            for (var i = 0; i < count; i++)
            {
                var joint = joints[start + i];
                joint.Parent += joint.Parent >= start ? count : 0;
                joint.Offset.x *= -1f;
                joint.Swing *= -1f;
                joint.Fin *= -1f;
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
                previous = open;
            }

            return clear == (1 << sockets.Length) - 1;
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
