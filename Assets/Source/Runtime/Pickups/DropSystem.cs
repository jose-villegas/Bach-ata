using LunarDeploy.Combat;
using LunarDeploy.Player;
using LunarDeploy.Rules;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Pickups
{
    /// <summary>
    /// Rolls each killed enemy's <see cref="Drop"/> before <see cref="DeathSystem"/> destroys it.
    /// A kill leaves health at or below zero; an enemy that just flew off still has health, so it
    /// drops nothing. Drops are capped: none of any kind while <see cref="WinRules.MaxPickups"/> are
    /// on the board (<see cref="PickupsOnBoard"/>, counted by a small job first). Power drops are paced: after one, none for <see cref="WinRules.PowerDropCooldown"/>
    /// seconds of play. That shared gate makes this one small single-threaded job (a few kills a step).
    /// </summary>
    [BurstCompile]
    [RequireMatchingQueriesForUpdate]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    public partial struct DropSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingleton<WinRules>(out var rules);
            var onBoard = new NativeReference<int>(state.WorldUpdateAllocator);
            state.Dependency = new CountPickupsJob { Count = onBoard }.Schedule(state.Dependency);
            state.Dependency = new DropJob
            {
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                PrefabTransforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                GameState = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.GetSingletonEntity<GameState>(),
                PowerCooldown = rules.PowerDropCooldown,
                OnBoard = onBoard,
                MaxPickups = rules.MaxPickups,
                Rules = rules,
                Player = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player) ? player : Entity.Null,
                Healths = SystemAPI.GetComponentLookup<Health>(true),
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(true),
                LevelStats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
                Seed = state.GlobalSystemVersion,
            }.Schedule(state.Dependency);
        }

        /// <summary>
        /// What the player lacks, x for health (<see cref="DropPity.HealthNeed"/>) and y for power
        /// (<see cref="DropPity.PowerDeficit"/>); zero without a player.
        /// </summary>
        internal static float2 Needs(Entity player, in ComponentLookup<Health> healths, in ComponentLookup<WeaponLevel> levels, in BufferLookup<WeaponLevelStats> stats, in GameState state, int paceRounds)
        {
            var needs = float2.zero;
            if (healths.HasComponent(player))
            {
                var health = healths[player];
                needs.x = DropPity.HealthNeed(health.Value, health.Max, state.Lives, state.MaxLives);
            }

            if (levels.HasComponent(player) && stats.HasBuffer(player))
            {
                needs.y = DropPity.PowerDeficit(state.RoundsCleared, paceRounds, levels[player].Level, stats[player].Length - 1);
            }

            return needs;
        }

        /// <summary>Which pickup a roll in [0, 1) picks: health first, then power, then shield, else none.</summary>
        internal static Entity Pick(in Drop drop, float roll)
        {
            if (roll < drop.HealthChance)
            {
                return drop.HealthPrefab;
            }

            if (roll < drop.HealthChance + drop.PowerChance)
            {
                return drop.PowerPrefab;
            }

            return roll < drop.HealthChance + drop.PowerChance + drop.ShieldChance ? drop.ShieldPrefab : Entity.Null;
        }

        [BurstCompile]
        [WithAll(typeof(EnemyTag), typeof(Dead))]
        private partial struct DropJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            [ReadOnly] public ComponentLookup<LocalTransform> PrefabTransforms;
            public ComponentLookup<GameState> GameState;
            public Entity GameStateEntity;
            public float PowerCooldown;
            public NativeReference<int> OnBoard;
            public int MaxPickups;
            public WinRules Rules;
            public Entity Player;
            [ReadOnly] public ComponentLookup<Health> Healths;
            [ReadOnly] public ComponentLookup<WeaponLevel> Levels;
            [ReadOnly] public BufferLookup<WeaponLevelStats> LevelStats;
            public uint Seed;

            private void Execute(Entity entity, in Health health, in LocalTransform transform, in Drop drop)
            {
                if (health.Value > 0)
                {
                    return;
                }

                var random = Random.CreateFromIndex(math.hash(new uint2(Seed, (uint)entity.Index)));
                var prefab = Pick(WithPity(drop), random.NextFloat());
                // A full board refuses it before the power cooldown starts, so the next power drop isn't lost to it.
                var reserved = GameState[GameStateEntity].WormDropsThisStep;
                if (prefab == Entity.Null || (MaxPickups > 0 && OnBoard.Value + reserved >= MaxPickups) || (prefab == drop.PowerPrefab && !TakePowerDrop()))
                {
                    return;
                }

                PickupsOnBoard.TryTake(OnBoard, MaxPickups);

                var pickupTransform = PrefabTransforms[prefab];
                pickupTransform.Position.xy = transform.Position.xy;
                var pickup = Commands.Instantiate(prefab);
                Commands.SetComponent(pickup, pickupTransform);
            }

            // The drop's chances with the pity rules applied (DropPity.Chances); the shield's, which
            // has none, is rolled after them in what they leave.
            private Drop WithPity(Drop drop)
            {
                var state = GameState[GameStateEntity];
                var needs = Needs(Player, Healths, Levels, LevelStats, state, Rules.PowerPaceRounds);
                var chances = DropPity.Chances(drop.HealthChance, drop.PowerChance, needs.x, needs.y, state, Rules);
                drop.HealthChance = chances.x;
                drop.PowerChance = chances.y;
                drop.ShieldChance = math.min(drop.ShieldChance, math.max(0f, 1f - chances.x - chances.y));
                return drop;
            }

            // False while the cooldown runs; otherwise starts it and allows this drop.
            private bool TakePowerDrop()
            {
                var gameState = GameState.GetRefRW(GameStateEntity);
                if (gameState.ValueRO.ElapsedSeconds < gameState.ValueRO.NextPowerDropAt)
                {
                    return false;
                }

                gameState.ValueRW.NextPowerDropAt = gameState.ValueRO.ElapsedSeconds + PowerCooldown;
                return true;
            }
        }
    }
}
