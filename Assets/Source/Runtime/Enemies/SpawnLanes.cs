using BachAta.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Enemies
{
    /// <summary>
    /// Flank waves, baked once on the spawner entity: from round to round a growing share of enemies
    /// enters from the left or right edge at mid-height, angled inward and down, so a wide fan held at
    /// the bottom centre no longer covers every entry.
    /// </summary>
    public struct EnemyEntry : IComponentData
    {
        public float SideChance;
        public float SideChancePerRound;
        public float MaxSideChance;

        /// <summary>Entry height range, as fractions of the playfield's half-height (min, max).</summary>
        public float2 SideHeight;

        /// <summary>Entry angle range below horizontal, radians (min, max).</summary>
        public float2 SideAngleRadians;
    }

    /// <summary>Where and which way a new enemy enters. Pure, so it is unit-tested without a World.</summary>
    public static class SpawnLanes
    {
        /// <summary>The share of spawns that flank after <paramref name="roundsCleared"/> rounds.</summary>
        public static float SideChance(in EnemyEntry entry, int roundsCleared)
        {
            return math.clamp(entry.SideChance + entry.SideChancePerRound * roundsCleared, 0f, entry.MaxSideChance);
        }

        /// <summary>
        /// Picks the entry. With no flank chance (or <paramref name="topOnly"/>, used under stress so
        /// benchmark load stays comparable) it draws exactly what the top lane always drew, so a seed
        /// replays the same way.
        /// </summary>
        public static void Place(ref Random random, in EnemyEntry entry, int roundsCleared, float2 halfExtents, float speed,
            bool topOnly, out float2 position, out float2 velocity)
        {
            var chance = topOnly ? 0f : SideChance(entry, roundsCleared);
            if (chance <= 0f || random.NextFloat() >= chance)
            {
                position = new float2(random.NextFloat(-halfExtents.x + 1f, halfExtents.x - 1f), halfExtents.y + MovementSystem.SpawnOffset);
                velocity = new float2(0f, -speed);
                return;
            }

            // Left or right edge, just outside it; heading inward and down.
            var side = random.NextBool() ? 1f : -1f;
            var height = halfExtents.y * random.NextFloat(entry.SideHeight.x, entry.SideHeight.y);
            var angle = random.NextFloat(entry.SideAngleRadians.x, entry.SideAngleRadians.y);
            position = new float2(side * (halfExtents.x + MovementSystem.SpawnOffset), height);
            velocity = new float2(-side * math.cos(angle), -math.sin(angle)) * speed;
        }
    }
}
