using LunarDeploy.Combat;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace LunarDeploy.Pickups
{
    /// <summary>
    /// Counts how long the player has held the gun at max power (<see cref="GameState.FullPowerSeconds"/>)
    /// and full health on every life (<see cref="GameState.FullHealthSeconds"/>), each back to 0 once
    /// it isn't: the longer one is full, the more drops lean to the other (<see cref="DropPity.FullShare"/>).
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateBefore(typeof(DropSystem))]
    public partial struct FullTimeSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            state.Dependency = new FullTimeJob
            {
                Player = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player) ? player : Entity.Null,
                Healths = SystemAPI.GetComponentLookup<Health>(true),
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(true),
                LevelStats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule(state.Dependency);
        }

        [BurstCompile]
        private partial struct FullTimeJob : IJobEntity
        {
            public Entity Player;
            [ReadOnly] public ComponentLookup<Health> Healths;
            [ReadOnly] public ComponentLookup<WeaponLevel> Levels;
            [ReadOnly] public BufferLookup<WeaponLevelStats> LevelStats;
            public float DeltaTime;

            private void Execute(ref GameState gameState)
            {
                if (!gameState.IsPlaying)
                {
                    return;
                }

                var powerFull = Levels.HasComponent(Player) && LevelStats.HasBuffer(Player) && LevelStats[Player].Length > 1
                    && Levels[Player].Level >= LevelStats[Player].Length - 1;
                var healthFull = false;
                if (Healths.HasComponent(Player))
                {
                    var health = Healths[Player];
                    healthFull = DropPity.HealthNeed(health.Value, health.Max, gameState.Lives, gameState.MaxLives) <= 0f;
                }

                gameState.FullPowerSeconds = powerFull ? gameState.FullPowerSeconds + DeltaTime : 0f;
                gameState.FullHealthSeconds = healthFull ? gameState.FullHealthSeconds + DeltaTime : 0f;
            }
        }
    }
}
