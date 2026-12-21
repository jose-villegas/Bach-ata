using BachAta.Effects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    // The web stays on the same patch of mesh through row shifts. A square of springs
    // becomes concentric rings as the corners are drawn towards the casting point.
    internal struct BossWeb
    {
        private int2 anchor;
        private int wraps;

        internal int Rings { get; private set; }

        internal void Attach(in Grid grid, float2 target, in SpecialSettings settings)
        {
            if (grid.Spacing <= 0f || Rings > 0)
            {
                return;
            }

            Rings = math.clamp((int)math.round(settings.WebRadius / grid.Spacing), 2, 6);
            wraps = grid.Wraps;
            // Lead the scroll so the warned patch reaches the ship's last position on release.
            target.y += grid.ScrollSpeed * settings.Warning;
            anchor = (int2)math.round(grid.ToGrid(target));
            anchor = math.clamp(anchor, new int2(Rings), new int2(grid.Columns, grid.Rows) - 1 - Rings);
        }

        internal readonly int2 Centre(in Grid grid)
        {
            var shifted = (grid.Wraps - wraps + grid.Rows) % grid.Rows;
            return anchor - new int2(0, shifted);
        }

        internal readonly float Radius(float spacing, float radius)
        {
            return math.clamp(radius, Rings * spacing * 0.8f, Rings * spacing * 1.1f);
        }

        internal readonly float2 Pull(int2 offset, float spacing, float tension, in SpecialSettings settings)
        {
            var ring = math.cmax(math.abs(offset));
            var radius = Radius(spacing, settings.WebRadius);
            var knot = math.normalizesafe((float2)offset) * (radius * ring / Rings);
            var pull = (knot - (float2)offset * spacing) * tension;

            // Apply the worm's falloff in circular coordinates so the rim stays on the warned vertices.
            var depth = math.clamp(settings.WebDepth, GridSystem.MinHoldStrength, 0f);
            var twist = -math.radians(math.clamp(settings.WebTwistDegrees, 0f, 90f));
            return pull + GridSystem.Hold(knot, float2.zero, radius, depth * tension, twist * tension);
        }

        internal static int2 Around(int ring, int step)
        {
            var length = 2 * ring;
            var t = step % length - ring;
            return (step / length % 4) switch
            {
                0 => new int2(t, -ring),
                1 => new int2(ring, t),
                2 => new int2(-t, ring),
                _ => new int2(-ring, -t),
            };
        }

        internal static float2 Point(in Grid grid, NativeArray<float2> offsets, int2 cell)
        {
            cell = math.clamp(cell, int2.zero, new int2(grid.Columns, grid.Rows) - 1);
            var index = cell.y * grid.Columns + cell.x;
            return grid.Rest(index) + offsets[index] - new float2(0f, grid.Scroll);
        }
    }

    // Share the last simulated rim between steering and the volley guard. The ship
    // responds to the exact polygon it saw, including wakes and bullet impacts.
    internal struct WebOutline : IComponentData
    {
        private FixedList512Bytes<float2> rim;
        private float speed;

        internal void Trace(in BossSpecial special, in Grid grid, NativeArray<float2> offsets)
        {
            rim.Clear();
            if (!special.WebBound || !special.Active)
            {
                return;
            }

            speed = math.clamp(special.Tuning.WebSpeed, 0.1f, 1f);
            var centre = special.Web.Centre(grid);
            var rings = special.Web.Rings;
            for (var i = 0; i < rings * 8; i++)
            {
                rim.Add(BossWeb.Point(grid, offsets, centre + BossWeb.Around(rings, i)));
            }
        }

        internal readonly float SpeedAt(float2 point)
        {
            if (rim.Length == 0)
            {
                return 1f;
            }

            var inside = false;
            var a = rim[rim.Length - 1];
            foreach (var b in rim)
            {
                if ((a.y > point.y) != (b.y > point.y))
                {
                    var t = (point.y - a.y) / (b.y - a.y);
                    inside ^= point.x < math.lerp(a.x, b.x, t);
                }

                a = b;
            }

            return inside ? speed : 1f;
        }
    }
}
