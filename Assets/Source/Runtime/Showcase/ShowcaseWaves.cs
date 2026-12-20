using System.Collections.Generic;
using Unity.Mathematics;

namespace BachAta.Showcase
{
    /// <summary>Which enemy a placement uses: the prefabs ranked by speed (scouts fastest, gunships slowest).</summary>
    internal enum ShowcaseRole : byte
    {
        Scout,
        Turret,
        Gunship,
    }

    /// <summary>One enemy to place: where, and which way it flies (a unit direction; the prefab sets the speed).</summary>
    internal struct ShowcasePlacement
    {
        public ShowcaseRole Role;
        public float2 Position;
        public float2 Direction;
    }

    /// <summary>
    /// The showcase's choreography, in place of the spawner: formations in rotation, entering the
    /// way the game's own lanes do (over the top, or in from a flank angled down), so a late-game
    /// crowd reads as waves, not noise. Pure: positions only.
    /// </summary>
    internal static class ShowcaseWaves
    {
        internal const int Formations = 6;

        // Just outside the playfield, where the spawner itself enters.
        private const float Offscreen = 0.8f;

        private static readonly float2 Down = new(0f, -1f);

        /// <summary>Formation <paramref name="index"/> (any integer; they repeat every <see cref="Formations"/>).</summary>
        internal static void Formation(int index, float2 half, List<ShowcasePlacement> into)
        {
            var top = 1f + Offscreen / half.y;
            switch (((index % Formations) + Formations) % Formations)
            {
                case 0:
                    Row(into, ShowcaseRole.Scout, half, top, new[] { -0.84f, -0.56f, -0.28f, 0f, 0.28f, 0.56f, 0.84f });
                    break;
                case 1:
                    Flank(into, half, -1f, 4);
                    break;
                case 2:
                    // One gunship: its stream is the densest fire on the board.
                    Row(into, ShowcaseRole.Gunship, half, top, new[] { 0f });
                    Row(into, ShowcaseRole.Turret, half, top + 0.12f, new[] { -0.55f, 0.55f });
                    break;
                case 3:
                    Flank(into, half, 1f, 4);
                    break;
                case 4:
                    Vee(into, half, top);
                    break;
                default:
                    Row(into, ShowcaseRole.Turret, half, top, new[] { -0.6f, 0f, 0.6f });
                    break;
            }
        }

        /// <summary>
        /// Refill formation <paramref name="index"/>: flanks of <paramref name="flankScouts"/>,
        /// alternating sides, interleaved with the rotation's formations, all entering from off screen
        /// as the spawner's do.
        /// </summary>
        internal static void Refill(int index, float2 half, int flankScouts, List<ShowcasePlacement> into)
        {
            if (index % 2 == 0)
            {
                Flank(into, half, index / 2 % 2 == 0 ? -1f : 1f, flankScouts);
            }
            else
            {
                Formation(index / 2, half, into);
            }
        }

        // A row across the board at a height (fractions of the half extents), flying straight down.
        private static void Row(List<ShowcasePlacement> into, ShowcaseRole role, float2 half, float height, float[] columns)
        {
            foreach (var column in columns)
            {
                into.Add(new ShowcasePlacement { Role = role, Position = new float2(column * half.x, height * half.y), Direction = Down });
            }
        }

        // Scouts in from one edge (side -1 = left) at mid-height, staggered, angled in and down.
        private static void Flank(List<ShowcasePlacement> into, float2 half, float side, int scouts)
        {
            var direction = math.normalize(new float2(-side, -0.45f));
            for (var i = 0; i < scouts; i++)
            {
                var position = new float2(side * (half.x + Offscreen + i * 0.7f), half.y * (0.75f - i * 0.08f));
                into.Add(new ShowcasePlacement { Role = ShowcaseRole.Scout, Position = position, Direction = direction });
            }
        }

        // Five scouts in a V, the point leading.
        private static void Vee(List<ShowcasePlacement> into, float2 half, float top)
        {
            for (var i = -2; i <= 2; i++)
            {
                var position = new float2(i * 0.3f * half.x, (top + math.abs(i) * 0.08f) * half.y);
                into.Add(new ShowcasePlacement { Role = ShowcaseRole.Scout, Position = position, Direction = Down });
            }
        }
    }
}
