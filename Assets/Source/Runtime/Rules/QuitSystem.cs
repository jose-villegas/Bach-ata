using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using BachAta.Worms;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Rules
{
    /// <summary>
    /// QUIT TO MENU, from the pause or the result screen: the game goes back to its intro behind the menu. Every
    /// enemy dies as the shockwave kills, leaving its scar and its sparks without a shake; bullets, pickups, worm
    /// holes and a wave in flight go; the phase is <see cref="GamePhase.Ready"/>; the ship, whole again with its
    /// starting lives, cruises again from wherever it is, its speed warming up, and the grid gathers its menu speed
    /// and wake again (<see cref="GridCruise"/>). The rest of the round is reset by START (<see cref="RestartSystem"/>).
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct QuitSystem : ISystem
    {
        private EntityQuery clearedQuery;
        private EntityQuery requestQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            clearedQuery = SystemAPI.QueryBuilder().WithAny<PlayerBulletTag, EnemyBulletTag, Pickup, WormHole, LoomDissolve>()
                .WithAny<BossBody, BossPart, Minion, BossRequest, BossDebris>().Build();
            requestQuery = SystemAPI.QueryBuilder().WithAll<QuitRequest>().Build();
            state.RequireForUpdate(requestQuery);
        }

        // A sync point only on the frame of a quit, like a restart.
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var commands = new EntityCommandBuffer(Allocator.Temp);
            commands.DestroyEntity(clearedQuery, EntityQueryCaptureMode.AtPlayback);
            commands.DestroyEntity(requestQuery, EntityQueryCaptureMode.AtPlayback);
            KillEnemies(ref state);

            foreach (var wave in SystemAPI.Query<RefRW<Shockwave>>())
            {
                wave.ValueRW = default;
            }

            foreach (var gameState in SystemAPI.Query<RefRW<GameState>>())
            {
                gameState.ValueRW.Phase = GamePhase.Ready;
                gameState.ValueRW.Practice = BossGoal.None;
                gameState.ValueRW.Stage = default;
                gameState.ValueRW.BossRemaining = 0;
            }

            // A game over leaves the ship wrecked and the lives spent; the intro shows it whole.
            foreach (var (gameState, initial) in SystemAPI.Query<RefRW<GameState>, RefRO<InitialGameState>>())
            {
                gameState.ValueRW.Lives = initial.ValueRO.Value.Lives;
            }

            foreach (var health in SystemAPI.Query<RefRW<Health>>().WithAll<PlayerTag>())
            {
                health.ValueRW.Value = health.ValueRO.Max;
            }

            foreach (var (cruise, cruising) in SystemAPI.Query<RefRW<ShipCruise>, EnabledRefRW<Cruising>>().WithAll<PlayerTag>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
            {
                cruise.ValueRW.Warmup = 0f;
                cruising.ValueRW = true;
            }

            foreach (var cruise in SystemAPI.Query<RefRW<GridCruise>>())
            {
                cruise.ValueRW.Blend = math.max(cruise.ValueRO.Blend, GridCruise.Waking);
            }

            commands.Playback(state.EntityManager);
            commands.Dispose();
        }

        // As the shockwave kills: marked dead (the destroy point removes them), a scar and a burst of sparks each.
        private void KillEnemies(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingletonEntity<Shockwave>(out var effects) || !SystemAPI.TryGetSingleton<ShockwaveSettings>(out var settings))
            {
                return;
            }

            var scarMarks = SystemAPI.GetBufferLookup<ScarMark>();
            var events = SystemAPI.GetBufferLookup<ExplosionEvent>();
            var scars = SystemAPI.GetComponentLookup<DeathScar>(true);
            var explosions = SystemAPI.GetComponentLookup<Explosion>(true);
            foreach (var (transform, dead, entity) in SystemAPI.Query<RefRO<LocalTransform>, EnabledRefRW<Dead>>().WithAll<EnemyTag>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState).WithEntityAccess())
            {
                if (dead.ValueRO)
                {
                    continue;
                }

                dead.ValueRW = true;
                if (scars.HasComponent(entity) && scarMarks.HasBuffer(effects))
                {
                    ScarMark.Post(scarMarks[effects], scars[entity], transform.ValueRO, settings.ScarLife);
                }

                if (explosions.HasComponent(entity) && events.HasBuffer(effects))
                {
                    var burst = explosions[entity];
                    burst.Trauma = 0f;
                    burst.SparkCount = ShockwaveSystem.WaveSparks(burst.SparkCount, settings.SparkScale);
                    events[effects].Add(new ExplosionEvent { Position = transform.ValueRO.Position.xy, Explosion = burst });
                }
            }
        }
    }
}
