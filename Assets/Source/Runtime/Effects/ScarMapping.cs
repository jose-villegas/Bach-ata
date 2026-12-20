using Unity.Collections;
using Unity.Mathematics;

namespace BachAta.Effects
{
    /// <summary>
    /// Maps a world position into the grid's mesh space (the UVs <see cref="GridRenderSystem"/> gives
    /// its surface) as the grid is drawn right now, with the scroll wraps folded in: the displaced
    /// triangle under the point, its rest cells blended by barycentric weights, so a scar lands
    /// exactly under what died however hard the grid is pushed, then stretches as it relaxes.
    /// </summary>
    public static class ScarMapping
    {
        // However hard the grid is pushed, the search never spans more squares than this.
        private const int MaxReach = 16;

        // On barycentric weights, which are ratios: independent of the grid's spacing.
        private const float EdgeTolerance = 1e-4f;

        /// <summary>
        /// How many squares from a point's own cell its drawn triangle can be: the largest
        /// displacement on the grid this frame, in squares, plus one. Once per frame.
        /// </summary>
        public static int SearchReach(in Grid grid, NativeArray<float2> displacement)
        {
            var largest = 0f;
            for (var i = 0; i < displacement.Length; i++)
            {
                largest = math.max(largest, math.lengthsq(displacement[i]));
            }

            return math.clamp((int)math.ceil(math.sqrt(largest) / grid.Spacing) + 1, 1, MaxReach);
        }

        /// <summary>
        /// A world position in mesh-space UV (u across the columns, v up the rows plus the wraps,
        /// repeating vertically), or false when it's off the mesh: the map would alias it onto a
        /// visible row (an enemy the shockwave kills above the screen), so callers skip it.
        /// <paramref name="reach"/> comes from <see cref="SearchReach"/>.
        /// </summary>
        public static bool TryToMeshUv(in Grid grid, NativeArray<float2> displacement, float2 world, int reach, out float2 uv)
        {
            var found = TryMeshCell(grid, displacement, world, reach, out var cell);
            uv = CellToUv(grid, cell);
            return found;
        }

        /// <summary>
        /// The rest cell (column, row) of the drawn mesh under a world point: the displaced triangle
        /// that holds it, its three rest cells blended by barycentric weights. Exactly what the
        /// surface shows at that point, since it interpolates its UVs the same way. False when no
        /// triangle holds it: the point is off the mesh.
        /// </summary>
        public static bool TryMeshCell(in Grid grid, NativeArray<float2> displacement, float2 world, int reach, out float2 cell)
        {
            // A drawn point sits at most `reach` squares from its rest cell, so the triangle holding
            // this point is within `reach` of the point's own cell; farther outside the mesh than
            // that, none can hold it.
            var own = grid.ToGrid(world);
            cell = default;
            if (math.any(own < -reach) || own.x > grid.Columns - 1 + reach || own.y > grid.Rows - 1 + reach)
            {
                return false;
            }

            var guess = (int2)math.floor(own);
            for (var ring = 0; ring <= reach; ring++)
            {
                if (TryRing(grid, displacement, world, guess, ring, out cell))
                {
                    return true;
                }
            }

            cell = default;
            return false;
        }

        // The squares at exactly `ring` steps (Chebyshev) from the guess.
        private static bool TryRing(in Grid grid, NativeArray<float2> displacement, float2 world, int2 guess, int ring, out float2 cell)
        {
            for (var dy = -ring; dy <= ring; dy++)
            {
                var step = math.abs(dy) == ring ? 1 : 2 * ring;
                for (var dx = -ring; dx <= ring; dx += math.max(1, step))
                {
                    if (TrySquare(grid, displacement, world, guess + new int2(dx, dy), out cell))
                    {
                        return true;
                    }
                }
            }

            cell = default;
            return false;
        }

        // A square's two triangles, split as the surface is: (i, i+C, i+1) and (i+1, i+C, i+C+1).
        private static bool TrySquare(in Grid grid, NativeArray<float2> displacement, float2 world, int2 square, out float2 cell)
        {
            cell = default;
            if (math.any(square < 0) || square.x > grid.Columns - 2 || square.y > grid.Rows - 2)
            {
                return false;
            }

            var index = square.y * grid.Columns + square.x;
            var corner = Drawn(grid, displacement, index);
            var right = Drawn(grid, displacement, index + 1);
            var up = Drawn(grid, displacement, index + grid.Columns);
            var diagonal = Drawn(grid, displacement, index + grid.Columns + 1);
            var at = (float2)square;
            if (TryWeights(world, corner, up, right, out var weights))
            {
                cell = weights.x * at + weights.y * (at + new float2(0f, 1f)) + weights.z * (at + new float2(1f, 0f));
                return true;
            }

            if (TryWeights(world, right, up, diagonal, out weights))
            {
                cell = weights.x * (at + new float2(1f, 0f)) + weights.y * (at + new float2(0f, 1f)) + weights.z * (at + 1f);
                return true;
            }

            return false;
        }

        // Where the mesh draws a grid point right now, as GridRenderSystem places it.
        private static float2 Drawn(in Grid grid, NativeArray<float2> displacement, int index)
        {
            return grid.Rest(index) + displacement[index] - new float2(0f, grid.Scroll);
        }

        // Barycentric weights of p in triangle (a, b, c); false when p is outside (or it's degenerate).
        private static bool TryWeights(float2 p, float2 a, float2 b, float2 c, out float3 weights)
        {
            weights = default;
            var area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (math.abs(area) < 1e-8f)
            {
                return false;
            }

            var wb = ((p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y)) / area;
            var wc = ((b.x - a.x) * (p.y - a.y) - (p.x - a.x) * (b.y - a.y)) / area;
            weights = new float3(1f - wb - wc, wb, wc);
            return math.all(weights >= -EdgeTolerance);
        }

        private static float2 CellToUv(in Grid grid, float2 cell)
        {
            return new float2(cell.x / grid.Columns, (cell.y + grid.Wraps) / grid.Rows);
        }
    }
}
