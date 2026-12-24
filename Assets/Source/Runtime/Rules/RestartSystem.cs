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
    /// "Play again" without reloading anything: clears every enemy and bullet, stops a shockwave the
    /// last round left mid-flight, then resets the round state, the spawner and the player to their
    /// baked starting values. Runs before the simulation
    /// so the first step after a restart already sees a clean field.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct RestartSystem : ISystem
    {
        private EntityQuery transientQuery;
        private EntityQuery bossQuery;
        private EntityQuery requestQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            transientQuery = SystemAPI.QueryBuilder().WithAny<EnemyTag, PlayerBulletTag, EnemyBulletTag, Spark, Pickup, WormHole, LoomDissolve>().Build();
            bossQuery = SystemAPI.QueryBuilder().WithAny<BossBody, BossRequest, BossDebris>().Build();
            requestQuery = SystemAPI.QueryBuilder().WithAll<RestartRequest>().Build();
            state.RequireForUpdate(requestQuery);
        }

        // A deliberate sync point, only on the frame a restart is requested. Destroys go through a
        // command buffer like everywhere else, played back immediately.
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var commands = new EntityCommandBuffer(Allocator.Temp);
            commands.DestroyEntity(transientQuery, EntityQueryCaptureMode.AtPlayback);
            commands.DestroyEntity(bossQuery, EntityQueryCaptureMode.AtPlayback);
            commands.DestroyEntity(requestQuery, EntityQueryCaptureMode.AtPlayback);

            // A wave frozen mid-flight by the game over would resume into the new round and clear it.
            foreach (var wave in SystemAPI.Query<RefRW<Shockwave>>())
            {
                wave.ValueRW = default;
            }

            foreach (var marks in SystemAPI.Query<DynamicBuffer<ScarMark>>())
            {
                marks.Clear();
            }

            foreach (var loops in SystemAPI.Query<DynamicBuffer<ScarLoop>>())
            {
                loops.Clear();
            }

            ResetRun(ref state, commands);

            foreach (var (health, invulnerability) in SystemAPI.Query<RefRW<Health>, RefRW<Invulnerability>>().WithAll<PlayerTag>())
            {
                health.ValueRW.Value = health.ValueRO.Max;
                invulnerability.ValueRW.Remaining = invulnerability.ValueRO.OnRespawn;
            }

            // A ship still cruising behind the menu flies itself home (ShipCruiseSystem); the rest jump there.
            foreach (var (transform, spawn) in SystemAPI.Query<RefRW<LocalTransform>, RefRO<PlayerSpawn>>().WithAll<PlayerTag>().WithNone<Cruising>())
            {
                transform.ValueRW.Position = spawn.ValueRO.Position;
                transform.ValueRW.Rotation = quaternion.identity;
            }

            foreach (var movement in SystemAPI.Query<RefRW<PlayerMovement>>().WithNone<Cruising>())
            {
                movement.ValueRW.Lean = 0f;
            }

            foreach (var weapon in SystemAPI.Query<RefRW<Weapon>>())
            {
                weapon.ValueRW.Timer = 0f;
            }

            foreach (var level in SystemAPI.Query<RefRW<WeaponLevel>>())
            {
                level.ValueRW.Level = 0;
            }

            foreach (var shield in SystemAPI.Query<RefRW<Shield>>())
            {
                shield.ValueRW.Points = 0;
                shield.ValueRW.Level = 0;
                shield.ValueRW.LastHitAt = Shield.Never;
                shield.ValueRW.NextScarAt = 0f;
                shield.ValueRW.BrokeAt = Shield.Never;
                shield.ValueRW.BreakScarsLeft = 0;
            }

            commands.Playback(state.EntityManager);
            commands.Dispose();
        }

        private void ResetRun(ref SystemState state, EntityCommandBuffer commands)
        {
            var wins = 0;
            var practice = BossGoal.None;
            var seed = default(RunSeed);
            var assisted = false;
            foreach (var request in SystemAPI.Query<RefRO<RestartRequest>>())
            {
                wins = math.max(wins, request.ValueRO.Wins);
                practice = request.ValueRO.Practice;
                assisted |= request.ValueRO.Assisted;
                seed = practice == BossGoal.None ? request.ValueRO.Seed : default;
            }

            foreach (var (gameState, initial) in SystemAPI.Query<RefRW<GameState>, RefRO<InitialGameState>>())
            {
                gameState.ValueRW = initial.ValueRO.Value;
                gameState.ValueRW.Wins = practice == BossGoal.None ? wins : 0;
                gameState.ValueRW.Practice = practice;
                gameState.ValueRW.Seed = seed;
                gameState.ValueRW.Assisted = assisted;
                BossRequest.Post(commands, gameState.ValueRO);
            }

            foreach (var (spawner, initial) in SystemAPI.Query<RefRW<EnemySpawner>, RefRO<InitialEnemySpawner>>())
            {
                spawner.ValueRW = initial.ValueRO.Value;
                spawner.ValueRW.Random = seed.Stream(initial.ValueRO.Value.Random);
            }

            foreach (var (spawner, initial) in SystemAPI.Query<RefRW<WormSpawner>, RefRO<InitialWormSpawner>>())
            {
                spawner.ValueRW = initial.ValueRO.Value;
                spawner.ValueRW.Random = seed.Stream(initial.ValueRO.Value.Random);
            }
        }
    }
}
