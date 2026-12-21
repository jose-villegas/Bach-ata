using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    internal readonly struct BossSpan
    {
        internal readonly float2 Centre;
        internal readonly float2 Axis;
        internal readonly float2 Size;
        internal readonly float Bend;

        internal BossSpan(float2 a, float2 b, float width, float overlap, float bend = 0f)
        {
            Centre = (a + b) * 0.5f;
            Axis = b - a;
            Size = new float2(math.length(Axis) + overlap, width);
            Bend = bend;
        }
    }

    // X is a fraction of the live link, Y a perpendicular offset in the generator's design space.
    [InternalBufferCapacity(0)]
    internal struct BossPlate : IBufferElementData
    {
        internal readonly PlateKind Kind;
        internal readonly int From;
        internal readonly int To;
        private readonly float2 start;
        private readonly float2 end;
        private readonly float overlap;
        private float width;
        private float bend;

        internal BossPlate(PlateKind kind, int from, int to, float2 start, float2 end, float overlap, float width)
        {
            Kind = kind;
            From = from;
            To = to;
            this.start = start;
            this.end = end;
            this.overlap = overlap;
            this.width = width;
            bend = 0f;
        }

        internal void Fit(in PlateSample sample)
        {
            width *= sample.Width;
            bend = sample.Bend;
        }

        internal readonly bool Visible(in BossJoint joint)
        {
            return !joint.Detached && joint.Size > 0f && (joint.Role == BossRole.Frame || joint.Part != Entity.Null);
        }

        internal readonly BossSpan Pose(DynamicBuffer<BossJoint> joints, float scale)
        {
            var origin = joints[From].Position;
            var axis = joints[To].Position - origin;
            var size = scale * joints[To].Size;
            var normal = math.normalizesafe(new float2(-axis.y, axis.x)) * size;
            var a = origin + start.x * axis + start.y * normal;
            var b = origin + end.x * axis + end.y * normal;
            if (end.y != 0f)
            {
                // Fold projecting fins toward the body before they reach the HUD or an edge.
                var centre = joints[0].Position;
                b = math.clamp(b, centre - new float2(276, 228) * scale, centre + new float2(276, 162) * scale);
                var edge = (320f - overlap * 0.5f) * scale;
                b.x = math.clamp(b.x, -edge, edge);
            }

            return new BossSpan(a, b, width * size, overlap * size, bend);
        }
    }

    internal static class BossPlateLayout
    {
        internal static void Build(in BossBody body, DynamicBuffer<BossJoint> joints, in BossSettings settings,
            in BossPlating plating, DynamicBuffer<BossPlate> plates)
        {
            plates.Clear();
            var random = new Unity.Mathematics.Random(math.hash(new uint2(body.Seed, 44u)) | 1u);
            var feathers = random.NextInt(2, 4);
            var sweep = random.NextFloat(0.65f, 1.2f);
            var length = joints[0].Trait == BossTrait.Carrier ? 150f : 116f;
            plates.Add(new BossPlate(PlateKind.Mantle, 0, 0, 0f, 0f, length, 0.9f));
            for (var i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                if (joint.Parent < 0)
                {
                    continue;
                }

                var clearance = joint.Parent == 0 ? settings.Module(joints[0].Role).Radius * 1.28f : 0f;
                var span = math.length(joint.Offset);
                var trim = math.min(0.7f, clearance / span);
                if (joint.Role == BossRole.Frame)
                {
                    Cover(plates, i, joint, feathers, sweep, trim);
                }
                else
                {
                    var end = math.max(trim, 1f - settings.Module(joint.Role).Radius / span);
                    var claw = joint.StepGroup != 0;
                    plates.Add(new BossPlate(claw ? PlateKind.Blade : PlateKind.Spar, joint.Parent, i,
                        new float2(trim, 0), new float2(end, 0), 5f, claw ? math.sign(joint.Fin) * 0.63f : 1f));
                }
            }

            for (var i = 0; i < plates.Length; i++)
            {
                ref var plate = ref plates.ElementAt(i);
                plate.Fit(new PlateSample(body.Seed, plate.Kind, plating.Profile(plate.Kind)));
            }
        }

        private static void Cover(DynamicBuffer<BossPlate> plates, int i, in BossJoint joint, int feathers, float sweep, float trim)
        {
            var side = joint.Fin < 0f ? -1f : 1f;
            var span = new float2(1f, 0f);
            var start = new float2(trim, 0f);
            if (joint.Brace >= 0)
            {
                var breadth = joint.Trait == BossTrait.Carrier ? 0.95f : 0.45f;
                plates.Add(new BossPlate(PlateKind.Shell, joint.Brace, i, new float2(0.08f, 0), span, 8f, side * breadth));
            }

            switch (joint.Trait)
            {
                case BossTrait.Wing:
                    Feathers(plates, i, joint, feathers, sweep, trim);
                    break;
                case BossTrait.Branch:
                    Carapace(plates, i, joint, trim, sweep);
                    break;
                case BossTrait.Spine:
                    var kind = joint.Fin == 0 ? PlateKind.Ridge : PlateKind.Shell;
                    plates.Add(new BossPlate(kind, joint.Parent, i, start, span, 16f, side * 0.89f));
                    break;
                case BossTrait.Carrier:
                    var hull = joint.Fin == 0;
                    plates.Add(new BossPlate(PlateKind.Ridge, joint.Parent, i, start, span, 16f, side * (hull ? 2.1f : 1f)));
                    break;
                case BossTrait.Octopus:
                    plates.Add(new BossPlate(PlateKind.Shell, joint.Parent, i, start, span, 14f, joint.Fin * 0.81f));
                    break;
                case BossTrait.Spider:
                    plates.Add(new BossPlate(PlateKind.Ridge, joint.Parent, i, start, span, 12f, side * 0.84f));
                    break;
                default:
                    plates.Add(new BossPlate(PlateKind.Shell, joint.Parent, i, start, span, 18f, side));
                    break;
            }

            if (joint.Fin != 0 && joint.Trait is BossTrait.Pincer or BossTrait.Comet)
            {
                var tip = new float2(1.11f, joint.Fin * sweep * 1.27f);
                plates.Add(new BossPlate(PlateKind.Blade, joint.Parent, i, new float2(math.max(0.28f, trim), 0f), tip, 12f, side));
            }
        }

        private static void Carapace(DynamicBuffer<BossPlate> plates, int i, in BossJoint joint, float trim, float sweep)
        {
            var breadth = math.abs(joint.Fin);
            var kind = breadth < 0.8f ? PlateKind.Ridge : PlateKind.Shell;
            var width = joint.Fin == 0 ? 1.7f : joint.Fin;
            var start = new float2(trim, 0f);
            plates.Add(new BossPlate(kind, joint.Parent, i, start, new float2(1f, 0f), 14f, width));
            if (breadth > 1f)
            {
                var end = new float2(1.18f, joint.Fin * sweep * 38f);
                plates.Add(new BossPlate(PlateKind.Blade, joint.Parent, i, start, end, 8f, math.sign(joint.Fin)));
            }
        }

        private static void Feathers(DynamicBuffer<BossPlate> plates, int i, in BossJoint joint, int count, float sweep, float trim)
        {
            var side = math.sign(joint.Fin);
            for (var k = 0; k < count; k++)
            {
                var t = (k + 0.5f) / count;
                var end = new float2(t + sweep * (1.1f - 0.36f * t), joint.Fin * (3.1f - t));
                plates.Add(new BossPlate(PlateKind.Blade, joint.Parent, i, new float2(math.max(t, trim), 0), end, 16f, side * 0.78f));
            }

            plates.Add(new BossPlate(PlateKind.Shell, joint.Parent, i, new float2(trim, 0f), new float2(1f, 0), 18f, side * 1.12f));
        }
    }
}
