using BachAta.Bosses;
using BachAta.Effects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Rendering
{
    internal partial class BossRenderSystem
    {
        private const int BurstSectors = 24;
        private const int BurstLines = 2 * BurstSectors;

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

            if (special.Pieces > 0)
            {
                DrawPattern(special, scale);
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

        private void DrawPattern(in BossSpecial special, float scale)
        {
            for (var i = 0; i < special.Pieces; i++)
            {
                var piece = special.Hazard(i);
                if (piece.Radius <= 0f)
                {
                    continue;
                }

                if (special.Kind == SpecialKind.Mines)
                {
                    Mine(piece, special, i, scale);
                }
                else if (piece.Elapsed < 0f)
                {
                    WarnPattern(piece, special, i, scale);
                }
                else
                {
                    PatternEdge(piece, special, i, scale);
                }
            }
        }

        private void WarnPattern(in BossHazard piece, in BossSpecial special, int index, float scale)
        {
            var batch = batches[Warning];
            var width = scale * (1.6f + special.Charge * 2f);
            if (special.Kind == SpecialKind.ShockRing)
            {
                if (index % 2 == 0)
                {
                    batch.Stroke(piece.A, piece.B, width);
                }
            }
            else
            {
                Dashes(batch, piece.A, piece.B, width);
            }

            var cue = special.Kind switch
            {
                SpecialKind.Pincers => piece.A.y != piece.B.y,
                SpecialKind.ShockRing => index % 6 == 0,
                _ => true,
            };
            if (cue)
            {
                PreviewMotion(piece, special, index, width);
            }

            if (index == 0 || (special.Kind == SpecialKind.Pincers && index == special.Pieces / 2))
            {
                var mount = special.Mounts[index == 0 ? 0 : 1];
                Dashes(batch, mount.Shoulder, piece.A, scale * 1.1f);
            }
        }

        private void PreviewMotion(in BossHazard piece, in BossSpecial special, int index, float width)
        {
            var next = special.Hazard(index, -special.Clock + special.Tuning.SweepTime * 0.1f);
            var axis = math.normalizesafe(next.B - piece.B);
            var size = piece.Radius;
            var origin = special.Kind == SpecialKind.Pincers ? (piece.A + piece.B) * 0.5f : piece.B;
            var centre = origin + axis * size * (1f + 2f * special.Charge);
            var cross = new float2(-axis.y, axis.x) * size;
            var tip = centre + axis * size;
            batches[Warning].Stroke(centre - cross, tip, width);
            batches[Warning].Stroke(centre + cross, tip, width);
        }

        private void PatternEdge(in BossHazard piece, in BossSpecial special, int index, float scale)
        {
            var batch = batches[Danger];
            var axis = math.normalizesafe(piece.B - piece.A);
            var edge = new float2(-axis.y, axis.x) * piece.Radius;
            var span = special.Kind == SpecialKind.Rotor ? 1 : special.Pieces / special.Mounts.Length;
            var start = index % span == 0;
            var end = (index + 1) % span == 0;
            // Cover the outer corners where two straight segments meet.
            var join = special.Kind == SpecialKind.Pincers ? piece.Radius : scale;
            var a = start ? piece.A : piece.A - axis * join;
            var b = end ? piece.B : piece.B + axis * join;
            batch.Stroke(a - edge, b - edge, scale * 2.3f);
            batch.Stroke(a + edge, b + edge, scale * 2.3f);
            batch.Stroke(piece.A, piece.B, scale * 3f);
            if (start)
            {
                Circle(batch, piece.A, piece.Radius, scale * 1.7f, false);
            }

            if (end)
            {
                Circle(batch, piece.B, piece.Radius, scale * 1.7f, false);
            }
        }

        private void Mine(in BossHazard piece, in BossSpecial special, int index, float scale)
        {
            var solid = piece.Elapsed >= 0f;
            var batch = batches[solid ? Danger : Warning];
            Circle(batch, piece.A, piece.Radius, scale * 3f, !solid);
            if (!solid)
            {
                var charge = BossPulse.WindUp(-piece.Elapsed, special.Tuning.Warning);
                Circle(batch, piece.A, piece.Radius * (1f - charge), scale * 2f, false);
                if (!special.Simultaneous || index == 0)
                {
                    Dashes(batch, special.Mounts[0].Shoulder, piece.A, scale);
                }

                return;
            }

            Circle(batch, piece.A, piece.Radius * piece.Elapsed / special.Tuning.Patterns.MineHold, scale * 2f, false);
            for (var i = 0; i < 6; i++)
            {
                math.sincos(i * math.PI / 6f, out var s, out var c);
                var ray = new float2(c, s) * piece.Radius;
                batch.Stroke(piece.A - ray, piece.A + ray, scale * 1.5f);
            }
        }

        private void DrawBurst(in MineBurst burst, float scale)
        {
            var age = burst.Progress;
            for (var i = 0; i < burst.Centres.Length; i++)
            {
                var random = new Random((uint)(i + 1) * 7919u);
                var phase = random.NextFloat(0f, 2f * math.PI);
                for (var line = 0; line < BurstLines; line++)
                {
                    // Offset the two broken rings by half a sector. Each fragment keeps its
                    // angle as the colour channels jump apart along the expanding radius.
                    var angle = phase + line * (math.PI / BurstSectors);
                    var offset = (line % 2 == 0 ? 0.16f : -0.22f) + random.NextFloat(-0.09f, 0.09f);
                    var length = random.NextFloat(0.45f, 1f);
                    var life = random.NextFloat(0.45f, 1f);
                    if (age >= life)
                    {
                        continue;
                    }

                    math.sincos(angle, out var s, out var c);
                    var direction = new float2(c, s);
                    var fade = 1f - math.smoothstep(life * 0.3f, life, age);
                    var tear = math.sin(line * 71f + math.floor(age * 12f) * 43f);
                    var radius = burst.Front + burst.Radius * (offset + tear * 0.13f);
                    var point = burst.Centres[i] + direction * radius;
                    var edge = new float2(-s, c) * (radius * math.PI / BurstSectors * length * fade);
                    var split = direction * (scale * 3f + burst.Radius * 0.09f * tear);
                    batches[Glitch].Stroke(point - edge - split, point + edge - split, scale * 3.5f * fade);
                    batches[Flash].Stroke(point - edge + split, point + edge + split, scale * 2.4f * fade);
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
            var batch = batches[special.Active ? Strands : Warning];
            var rings = special.Web.Rings;
            if (!special.Active)
            {
                var target = BossWeb.Point(grid, offsets, centre);
                Dashes(batch, special.Mounts[0].Shoulder, target, scale * (1f + special.Charge));
            }

            for (var ring = 1; ring <= rings; ring++)
            {
                var strength = math.saturate(special.Charge * rings - ring + 1f);
                if (strength > 0f)
                {
                    WebStrands(batch, grid, offsets, centre, ring, scale * 1.2f * strength);
                }
            }
        }

        // The grid draws the rings and their fading extensions. Only the diagonals need extra strokes.
        private static void WebStrands(Batch batch, in Grid grid, NativeArray<float2> offsets, int2 centre, int ring, float width)
        {
            for (var i = 0; i < ring * 8; i += 2)
            {
                var offset = BossWeb.Around(ring, i);
                var cell = centre + offset;
                var inner = cell - (int2)math.sign((float2)offset);
                if (cell.y >= 0 && inner.y >= 0)
                {
                    batch.Stroke(BossWeb.Point(grid, offsets, cell), BossWeb.Point(grid, offsets, inner), width);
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
