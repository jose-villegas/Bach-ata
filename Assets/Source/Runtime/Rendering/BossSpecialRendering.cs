using BachAta.Bosses;
using BachAta.Effects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Rendering
{
    internal partial class BossRenderSystem
    {
        private void DrawRoute(in BossRoute route, DynamicBuffer<BossJoint> joints, float scale)
        {
            if (!route.Warning || route.Kind is not (RouteKind.Swoop or RouteKind.Lunge))
            {
                return;
            }

            var origin = joints[0].Position;
            Dashes(batches[Warning], origin, origin + route.Destination, 2.5f * scale);
            foreach (var joint in joints)
            {
                if (joint.Part != Entity.Null)
                {
                    var target = joint.Position + route.Destination;
                    Dashes(batches[Warning], target - route.Destination * 0.26f, target, 1.8f * scale);
                }
            }
        }

        private void DrawSpecial(in BossSpecial special, float scale)
        {
            if (special.Kind == SpecialKind.None || special.Spent)
            {
                return;
            }

            if (special.Kind == SpecialKind.Web)
            {
                if (special.WebBound)
                {
                    Web(special, scale);
                }

                return;
            }

            for (var i = 0; i < special.Mounts.Length; i++)
            {
                var mount = special.Mounts[i];
                if (mount.Part == Entity.Null)
                {
                    continue;
                }

                if (special.Kind != SpecialKind.Barrage && special.Segment(i, 0f, out var a, out var b))
                {
                    Sweep(special, i, a, b, scale);
                }
            }
        }

        private void Sweep(in BossSpecial special, int index, float2 a, float2 b, float scale)
        {
            var solid = special.Contact(index);
            var batch = batches[solid ? Danger : Warning];
            var axis = math.normalizesafe(b - a);
            var edge = new float2(-axis.y, axis.x) * special.Radius;
            if (special.Kind == SpecialKind.Tentacles)
            {
                var links = batches[Plates + (int)PlateKind.Arm];
                for (var i = 0; i < BossSpecial.Links; i++)
                {
                    links.Plate(special.Link(index, i, a, b));
                }
            }
            else if (!solid)
            {
                // Preview the sweep direction along the floor.
                special.Segment(index, special.Tuning.SweepTime - special.Clock, out _, out var end);
                Dashes(batch, b + new float2(0, 0.16f), end + new float2(0, 0.16f), scale * 1.7f);
            }

            if (!solid)
            {
                var tension = BossPulse.WindUp(-special.Elapsed(index), special.Tuning.Warning);
                Dashes(batch, a, b, scale * (1.4f + 2.4f * tension));
                return;
            }

            batch.Stroke(a - edge, b - edge, scale * 2.3f);
            batch.Stroke(a + edge, b + edge, scale * 2.3f);
            batch.Stroke(a, b, scale * 4f);
            Circle(batch, b, special.Radius, scale * 2f, false);
        }

        private void DrawPulse(in BossPulse pulse, float2 point, float radius, float scale)
        {
            if (pulse.Charge > 0.01f)
            {
                var size = radius * math.lerp(2.2f, 1.12f, pulse.Charge);
                Circle(batches[Warning], point, size, scale * (0.9f + 2.3f * pulse.Charge), true);
            }

            if (pulse.Release > 0.01f)
            {
                var size = radius * math.lerp(2.9f, 1.12f, pulse.Release);
                Circle(batches[Flash], point, size, scale * 4f * pulse.Release, false);
            }
        }

        private void Web(in BossSpecial special, float scale)
        {
            var grid = SystemAPI.GetSingleton<BachAta.Effects.Grid>();
            var field = SystemAPI.GetSingletonEntity<BachAta.Effects.Grid>();
            var offsets = SystemAPI.GetBufferLookup<GridDisplacement>(true)[field].Reinterpret<float2>().AsNativeArray();
            var centre = special.Web.Centre(grid);
            var batch = batches[special.Active ? Guard : Warning];
            var rings = special.Web.Rings;
            if (!special.Active)
            {
                var target = BossWeb.Point(grid, offsets, centre);
                Dashes(batch, special.Mounts[0].Shoulder, target, scale * (1f + special.Charge));
            }

            for (var ring = 1; ring <= rings; ring++)
            {
                var strength = math.saturate(special.Charge * rings - ring + 1f);
                var outer = ring == rings;
                if (outer || strength > 0f)
                {
                    var width = scale * (outer ? 2.5f : 1.45f * strength);
                    WebRing(batch, grid, offsets, centre, ring, width, !special.Active && outer, strength);
                }
            }
        }

        private static void WebRing(Batch batch, in Grid grid, NativeArray<float2> offsets, int2 centre,
            int ring, float width, bool dashed, float strength)
        {
            for (var i = 0; i < ring * 8; i++)
            {
                var offset = BossWeb.Around(ring, i);
                var cell = centre + offset;
                var next = centre + BossWeb.Around(ring, i + 1);
                var a = BossWeb.Point(grid, offsets, cell);
                if ((!dashed || i % 2 == 0) && cell.y >= 0 && next.y >= 0)
                {
                    batch.Stroke(a, BossWeb.Point(grid, offsets, next), width);
                }

                // Every other knot reaches diagonally inward. Adjacent sides have opposite bias.
                if (i % 2 == 0 && strength > 0f && cell.y >= 0)
                {
                    var inner = cell - (int2)math.sign((float2)offset);
                    if (inner.y >= 0)
                    {
                        batch.Stroke(a, BossWeb.Point(grid, offsets, inner), width * strength * 0.8f);
                    }
                }
            }
        }

        private static void Circle(Batch batch, float2 centre, float radius, float width, bool dashed)
        {
            var last = centre + new float2(radius, 0f);
            for (var i = 1; i <= 20; i++)
            {
                math.sincos(i * math.PI * 0.1f, out var s, out var c);
                var next = centre + radius * new float2(c, s);
                if (!dashed || i % 2 == 0)
                {
                    batch.Stroke(last, next, width);
                }

                last = next;
            }
        }

        private static void Dashes(Batch batch, float2 a, float2 b, float width)
        {
            var count = math.clamp((int)math.ceil(math.distance(a, b) * 2.5f), 2, 32);
            var step = (b - a) / count;
            for (var i = 0; i < count; i++)
            {
                batch.Stroke(a + i * step, a + (i + 0.54f) * step, width);
            }
        }
    }
}
