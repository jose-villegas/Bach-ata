using BachAta.Bosses;
using BachAta.Combat;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Effects
{
    // One articulated body writes overlapping patches. Only the grid points under each
    // patch are visited; the parallel spring pass reads the combined load once per point.
    [BurstCompile]
    [WithDisabled(typeof(Dead))]
    internal partial struct BossWeightJob : IJobEntity
    {
        public Grid Grid;
        public BossSettings Settings;
        public NativeArray<float3> Loads;

        private void Execute(in BossBody body, in BossArm arm, in BossSpecial special,
            in DynamicBuffer<BossJoint> joints, in DynamicBuffer<BossPlate> plates)
        {
            var weight = Settings.Weight;
            var settle = math.smoothstep(0f, 1f, body.Load);
            if (settle == 0f || weight.Spread <= 0f)
            {
                return;
            }

            foreach (var plate in plates)
            {
                var joint = joints[plate.To];
                if (plate.Visible(joint))
                {
                    Press(plate.Pose(joints, body.Scale), weight.Armor * settle * (1f - joint.Lift));
                }
            }

            foreach (var joint in joints)
            {
                if (joint.Part != Entity.Null)
                {
                    var radius = Settings.Module(joint.Role).Radius * body.Scale;
                    Stamp(joint.Position, radius, math.PI * radius * radius * weight.Modules * settle * (1f - joint.Lift));
                    var pulse = joint.Pulse.Charge - joint.Pulse.Release;
                    if (pulse != 0f)
                    {
                        Stamp(joint.Position, radius, math.abs(pulse) * weight.Pulse * settle, math.sign(pulse));
                    }
                }
            }

            if (arm.Intent != ArmIntent.None)
            {
                System.Span<BossSpan> links = stackalloc BossSpan[BossArm.MaxPlates];
                var count = arm.Pose(links);
                for (var i = 0; i < count; i++)
                {
                    Press(links[i], weight.Arms * settle);
                }
            }

            PressSpecial(special, weight.Arms * settle);
        }

        internal void Press(in BossSpan span, float density)
        {
            var width = math.abs(span.Size.y);
            var mass = span.Size.x * width * density;
            if (mass <= 0f)
            {
                return;
            }

            // Distribute area along the swept centreline. A longer piece covers more
            // springs without getting heavier just because it has more samples.
            var axis = math.normalizesafe(span.Axis, new float2(1f, 0f));
            var sweep = new float2(-axis.y, axis.x) * (0.5f * span.Size.y * span.Bend);
            var stride = math.max(Grid.Spacing, Settings.Weight.Spread * 0.5f);
            var count = math.max(1, (int)math.ceil(span.Size.x / stride));
            for (var i = 0; i < count; i++)
            {
                var t = (2f * i + 1f) / count - 1f;
                var centre = span.Centre + axis * (t * span.Size.x * 0.5f) + sweep * (1f - t * t);
                Stamp(centre, width * 0.5f, mass / count);
            }
        }

        internal static float2 Offset(float3 load)
        {
            // Overlapping shells share one depression. Bound the depth even on a dense hull.
            return load.xy / (1f + load.z);
        }

        private void PressSpecial(in BossSpecial special, float density)
        {
            if (special.Spent || special.Kind is SpecialKind.None or SpecialKind.Barrage)
            {
                return;
            }

            if (special.Kind == SpecialKind.Web)
            {
                if (special.WebBound)
                {
                    Weave(special);
                }

                return;
            }

            for (var i = 0; i < special.Mounts.Length; i++)
            {
                if (!special.Segment(i, 0f, out var a, out var b))
                {
                    continue;
                }

                if (special.Kind == SpecialKind.Laser)
                {
                    Press(new BossSpan(a, b, special.Radius * 2f, 0f), density * special.Charge);
                    continue;
                }

                for (var link = 0; link < BossSpecial.Links; link++)
                {
                    Press(special.Link(i, link, a, b), density);
                }
            }
        }

        private void Weave(in BossSpecial special)
        {
            var web = special.Web;
            var centre = web.Centre(Grid);
            var tension = math.smoothstep(0f, 1f, special.Charge);
            var min = math.max(0, centre - web.Rings);
            var max = math.min(new int2(Grid.Columns, Grid.Rows) - 1, centre + web.Rings);
            for (var y = min.y; y <= max.y; y++)
            {
                for (var x = min.x; x <= max.x; x++)
                {
                    var pull = web.Pull(new int2(x, y) - centre, Grid.Spacing, special.Tuning.WebRadius);
                    Loads[y * Grid.Columns + x] += new float3(pull * tension, 0f);
                }
            }
        }

        private void Stamp(float2 centre, float radius, float mass, float direction = 1f)
        {
            if (mass <= 0f)
            {
                return;
            }

            var weight = Settings.Weight;
            var reach = weight.Spread + radius;
            var inverse = 1f / (reach * reach);
            var min = math.max(0, (int2)math.ceil(Grid.ToGrid(centre - reach)));
            var max = math.min(new int2(Grid.Columns, Grid.Rows) - 1, (int2)math.floor(Grid.ToGrid(centre + reach)));
            var sag = new float2(0f, math.clamp(weight.Sag, 0f, weight.Spread * 0.5f));
            var pull = math.saturate(weight.Pull);
            for (var y = min.y; y <= max.y; y++)
            {
                for (var x = min.x; x <= max.x; x++)
                {
                    var index = y * Grid.Columns + x;
                    var delta = centre - (Grid.Rest(index) - new float2(0f, Grid.Scroll));
                    var fade = math.saturate(1f - math.lengthsq(delta) * inverse);
                    Loads[index] += new float3((delta * pull - sag) * direction, 1f) * (mass * fade * fade);
                }
            }
        }
    }
}
