using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Weapons
{
    /// <summary>
    /// Copies the current level's stats into the <see cref="Weapon"/> when the level changes, and
    /// only then, so anything else that sets the weapon directly (the benchmark) keeps its values.
    /// </summary>
    [BurstCompile]
    [RequireMatchingQueriesForUpdate]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    // After the systems that change the level, so the gun changes on the same step.
    [UpdateAfter(typeof(PickupSystem))]
    [UpdateAfter(typeof(PlayerLifeSystem))]
    [UpdateBefore(typeof(PlayerWeaponSystem))]
    public partial struct WeaponLevelSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new ApplyJob().Schedule();
        }

        [BurstCompile]
        private partial struct ApplyJob : IJobEntity
        {
            private void Execute(ref Weapon weapon, ref WeaponLevel level, in DynamicBuffer<WeaponLevelStats> levels)
            {
                if (level.Level == level.Applied || levels.Length == 0)
                {
                    return;
                }

                level.Level = math.clamp(level.Level, 0, levels.Length - 1);
                var stats = levels[level.Level];
                weapon.Count = stats.Count;
                weapon.SpreadRadians = stats.SpreadRadians;
                weapon.Interval = stats.Interval;
                level.Applied = level.Level;
            }
        }
    }
}
