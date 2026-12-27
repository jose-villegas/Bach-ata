using Unity.Mathematics;

namespace BachAta.Player
{
    /// <summary>The shield's arithmetic: a pickup's gain, a hit's cost and a contact's toll. Pure, so it is unit-tested without a World.</summary>
    internal static class ShieldMath
    {
        /// <summary>The most its pool holds at its level: what it would hold had it lost none.</summary>
        internal static int Cap(in Shield shield)
        {
            return shield.Level * shield.PerLevel;
        }

        /// <summary>How much of <see cref="Cap"/> its pool holds, 0 to 1. Empty, 0.</summary>
        internal static float Left(in Shield shield)
        {
            var cap = Cap(shield);
            return cap > 0 ? math.saturate((float)shield.Points / cap) : 0f;
        }

        /// <summary>Whether it is at its top level.</summary>
        internal static bool AtTop(in Shield shield)
        {
            return shield.Level >= shield.Levels;
        }

        /// <summary>A pickup: a level more, up to its top, and <see cref="Shield.PerLevel"/> more points, up to <see cref="Cap"/>.</summary>
        internal static void Gain(ref Shield shield)
        {
            shield.Level = math.min(math.max(shield.Level, 0) + 1, shield.Levels);
            shield.Points = math.min(math.max(shield.Points, 0) + shield.PerLevel, Cap(shield));
        }

        /// <summary>
        /// The scale of the <paramref name="index"/>th outline it leaves on running dry, counting
        /// from 0: one growth bigger than the shield for the first, and one more for each after.
        /// </summary>
        internal static float BreakScale(in Shield shield, int index)
        {
            return shield.Size * math.pow(shield.BreakGrowth, index + 1);
        }

        /// <summary>
        /// Takes up to <paramref name="points"/> from its pool and returns how many it took. Run dry,
        /// it is gone: its level goes with it. A <see cref="Shield.Kept"/> one loses nothing.
        /// </summary>
        internal static int Spend(ref Shield shield, int points)
        {
            var spent = Exchange(shield.Points, points);
            if (shield.Kept)
            {
                return spent;
            }

            shield.Points -= spent;
            if (shield.Points <= 0)
            {
                shield.Points = 0;
                shield.Level = 0;
            }

            return spent;
        }

        /// <summary>
        /// What a contact costs each side: the shield gives up as many points as the other holds,
        /// and the other takes as much damage, until one runs out. The one holding more is left
        /// with the difference.
        /// </summary>
        internal static int Exchange(int shield, int other)
        {
            return math.max(0, math.min(shield, other));
        }
    }
}
