using System;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Worms;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [Serializable]
    internal struct BossStages : IComponentData
    {
        public int EveryRounds;
        public int MajorEvery;
        public float WarningSeconds;
        public float HealthGrowth;
        public float MaxHealthScale;
        public float MajorHealthScale;
        public float3 WarningTint;
        public float3 MajorTint;
        public float Sweeps;

        internal static bool Due(int cleared, int interval)
        {
            return interval >= 2 && (cleared + 1) % interval == 0;
        }

        internal readonly BossStage Next(int cleared)
        {
            if (!Due(cleared, EveryRounds))
            {
                return default;
            }

            var number = (cleared + 1) / EveryRounds;
            var major = MajorEvery > 0 && number % MajorEvery == 0;
            var growth = math.min(math.max(1f, MaxHealthScale), 1f + math.max(0f, HealthGrowth) * (number - 1));
            return new BossStage
            {
                Number = number,
                Major = major,
                HealthScale = growth * (major ? math.max(1f, MajorHealthScale) : 1f),
            };
        }
    }

    internal struct BossStage
    {
        internal int Number;
        internal bool Major;
        internal float HealthScale;
        internal float Warning;

        internal readonly bool Active => Number > 0;
        internal readonly BossGoal Goal => Number % 2 == 1 ? BossGoal.Core : BossGoal.Dismantle;

        internal readonly int Health(int value)
        {
            return math.max(1, (int)math.round(value * (Active ? HealthScale : 1f)));
        }
    }

    // Reserve the entire next round once the outgoing wave has cleared. Leave the spawner
    // in Break so it can roll the next ordinary wave against the ship's post-battle power.
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(GameRulesSystem))]
    [UpdateAfter(typeof(LoomDissolveSystem))]
    [UpdateBefore(typeof(DeathSystem))]
    internal partial struct BossStageSystem : ISystem
    {
        private EntityQuery outgoing;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            outgoing = SystemAPI.QueryBuilder().WithAny<EnemyBulletTag, WormHole, WormLink, LoomFold, LoomDissolve>().Build();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<BossStages>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<BossBody>() || SystemAPI.HasSingleton<BossRequest>())
            {
                return;
            }

            SystemAPI.TryGetSingleton<Stress>(out var stress);
            new StageJob
            {
                Games = SystemAPI.GetComponentLookup<GameState>(),
                Game = SystemAPI.GetSingletonEntity<GameState>(),
                DeltaTime = SystemAPI.Time.DeltaTime,
                Stress = stress.IsActive,
                Outgoing = outgoing,
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
            }.Schedule();
        }

        [BurstCompile]
        private partial struct StageJob : IJobEntity
        {
            public ComponentLookup<GameState> Games;
            public Entity Game;
            public float DeltaTime;
            public bool Stress;
            // Only record this system-owned handle. The ECB evaluates the query on the main thread.
            [NativeDisableUnsafePtrRestriction] public EntityQuery Outgoing;
            public EntityCommandBuffer Commands;

            private void Execute(in EnemySpawner spawner, in BossStages settings)
            {
                if (spawner.Phase != SpawnerPhase.Break)
                {
                    return;
                }

                ref var game = ref Games.GetRefRW(Game).ValueRW;
                if (!game.IsPlaying || game.Practice != BossGoal.None)
                {
                    return;
                }

                if (game.Stage.Active)
                {
                    game.Stage.Warning = math.saturate(game.Stage.Warning + DeltaTime / math.max(.01f, settings.WarningSeconds));
                    if (game.Stage.Warning >= 1f)
                    {
                        Commands.AddComponent<BossRequest>(Commands.CreateEntity());
                    }

                    return;
                }

                game.Stage = Stress ? default : settings.Next(game.RoundsCleared);
                if (game.Stage.Active)
                {
                    // Include projectiles and special encounters still queued by this same step.
                    Commands.DestroyEntity(Outgoing, EntityQueryCaptureMode.AtPlayback);
                    game.WormDropsThisStep = 0;
                }
            }
        }
    }
}
