using BachAta.Combat;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using BachAta.Worms;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Enemies
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateBefore(typeof(MovementSystem))]
    public partial struct EnemySpawnSystem : ISystem
    {
        private EntityQuery enemyQuery;
        private EntityQuery linkQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // A worm's links are left out: worms come and go on their own clock, never holding up a round.
            enemyQuery = SystemAPI.QueryBuilder().WithAll<EnemyTag>().WithNone<HealthOwner>().Build();
            linkQuery = SystemAPI.QueryBuilder().WithAll<WormLink>().Build();
            state.RequireForUpdate<Playfield>();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<Stress>(out var stress) && stress.Arena)
            {
                return;
            }

            SystemAPI.TryGetSingletonEntity<WormSpawner>(out var worms);
            SystemAPI.TryGetSingleton<WormSettings>(out var settings);
            new SpawnJob
            {
                Worms = worms,
                WormSpawners = SystemAPI.GetComponentLookup<WormSpawner>(true),
                Settings = settings,
                LinksPresent = !linkQuery.IsEmptyIgnoreFilter,
                Velocities = SystemAPI.GetComponentLookup<Velocity>(true),
                // Stress keeps the top lane only, so its load stays comparable run to run.
                TopOnly = stress.IsActive,
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                PrefabTransforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                GameState = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.GetSingletonEntity<GameState>(),
                // Dead enemies are destroyed at the end of the previous step, so the unfiltered count
                // is exact here and needs no sync on the Dead bits.
                AliveEnemies = enemyQuery.CalculateEntityCountWithoutFiltering(),
                HalfExtents = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                DeltaTime = SystemAPI.Time.DeltaTime,
                Player = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player) ? player : Entity.Null,
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(true),
                LevelStats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
            }.Schedule();
        }

        [BurstCompile]
        private partial struct SpawnJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            public Entity Worms;
            [ReadOnly] public ComponentLookup<WormSpawner> WormSpawners;
            public WormSettings Settings;
            public bool LinksPresent;
            [ReadOnly] public ComponentLookup<LocalTransform> PrefabTransforms;
            [ReadOnly] public ComponentLookup<Velocity> Velocities;
            public bool TopOnly;
            public ComponentLookup<GameState> GameState;
            public Entity GameStateEntity;
            public int AliveEnemies;
            public float2 HalfExtents;
            public float DeltaTime;
            public Entity Player;
            [ReadOnly] public ComponentLookup<WeaponLevel> Levels;
            [ReadOnly] public BufferLookup<WeaponLevelStats> LevelStats;

            private void Execute(ref EnemySpawner spawner, in DynamicBuffer<EnemyPrefabElement> prefabs, in EnemyEntry entry)
            {
                var gameState = GameState.GetRefRW(GameStateEntity);
                var roundsCleared = gameState.ValueRO.RoundsCleared;
                var slots = prefabs.Length;
                if (LinksPresent || (Worms != Entity.Null && WormSpawners[Worms].BlocksGunships(Settings, roundsCleared, DeltaTime)))
                {
                    slots -= spawner.GunshipSlots;
                }

                if (slots == 0 && spawner.Phase == SpawnerPhase.Spawning)
                {
                    return;
                }

                var count = SpawnerRounds.Step(ref spawner, DeltaTime, AliveEnemies, MultiplierCap(spawner), out var roundCleared);
                if (roundCleared)
                {
                    gameState.ValueRW.RoundsCleared++;
                }

                // Each enemy of a tick draws its own type and lane, so the extras spread across both.
                for (var i = 0; i < count; i++)
                {
                    var prefab = prefabs[spawner.Random.NextInt(slots)].Prefab;
                    Spawn(ref spawner, prefab, entry, roundsCleared);
                }
            }

            private void Spawn(ref EnemySpawner spawner, Entity prefab, in EnemyEntry entry, int roundsCleared)
            {
                // EnemyAuthoring always bakes a Velocity: its length is the prefab's speed.
                var speed = math.length(Velocities[prefab].Value);
                SpawnLanes.Place(ref spawner.Random, entry, roundsCleared, HalfExtents, speed, TopOnly, out var position, out var velocity);

                var transform = PrefabTransforms[prefab];
                transform.Position.xy = position;
                var enemy = Commands.Instantiate(prefab);
                Commands.SetComponent(enemy, transform);
                Commands.SetComponent(enemy, new Velocity { Value = velocity });
            }

            // The player's power sets how high this round's multiplier may roll.
            private float MultiplierCap(in EnemySpawner spawner)
            {
                if (!Levels.HasComponent(Player) || !LevelStats.HasBuffer(Player))
                {
                    return 1f;
                }

                return SpawnerRounds.MultiplierCap(Levels[Player].Level, LevelStats[Player].Length - 1, spawner.MaxMultiplier);
            }
        }
    }
}
