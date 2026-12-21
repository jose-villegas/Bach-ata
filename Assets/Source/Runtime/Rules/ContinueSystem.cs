using BachAta.Bosses;
using BachAta.Effects;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

namespace BachAta.Rules
{
    /// <summary>
    /// "Continue" after a victory: the run keeps its score, lives, weapon and rounds, but the level
    /// count rises (so every target grows) and the objectives start over from here. A
    /// <see cref="Shockwave"/> from the ship clears the board for the fresh start. Runs before the
    /// simulation, like <see cref="RestartSystem"/>.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    public partial struct ContinueSystem : ISystem
    {
        private EntityQuery requestQuery;
        private EntityQuery debrisQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            requestQuery = SystemAPI.QueryBuilder().WithAll<ContinueRequest>().Build();
            debrisQuery = SystemAPI.QueryBuilder().WithAll<BossDebris>().Build();
            state.RequireForUpdate(requestQuery);
        }

        /// <summary>The next level: one more win, and every objective counted from now.</summary>
        internal static void NextLevel(ref GameState gameState)
        {
            gameState.Phase = GamePhase.Playing;
            gameState.Wins++;
            gameState.LevelStartScore = gameState.Score;
            gameState.LevelStartKills = gameState.Kills;
            gameState.LevelStartRounds = gameState.RoundsCleared;
            gameState.LevelStartSeconds = gameState.ElapsedSeconds;
        }

        // A deliberate sync point, only on the frame a continue is requested. The request goes
        // through a command buffer, like every structural change, played back at once.
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var commands = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            commands.DestroyEntity(requestQuery, EntityQueryCaptureMode.AtPlayback);
            if (Continue(ref state, commands))
            {
                commands.DestroyEntity(debrisQuery, EntityQueryCaptureMode.AtPlayback);
                ClearFromTheShip(ref state);
            }

            commands.Playback(state.EntityManager);
            commands.Dispose();
        }

        private bool Continue(ref SystemState state, EntityCommandBuffer commands)
        {
            var continued = false;
            foreach (var gameState in SystemAPI.Query<RefRW<GameState>>())
            {
                if (gameState.ValueRO.Phase == GamePhase.Victory)
                {
                    NextLevel(ref gameState.ValueRW);
                    BossRequest.Post(commands, gameState.ValueRO);
                    continued = true;
                }
            }

            return continued;
        }

        private void ClearFromTheShip(ref SystemState state)
        {
            foreach (var (transform, invulnerability) in SystemAPI.Query<RefRO<LocalTransform>, RefRW<Invulnerability>>().WithAll<PlayerTag>())
            {
                invulnerability.ValueRW.Remaining = invulnerability.ValueRO.OnRespawn;
                if (SystemAPI.TryGetSingletonRW<Shockwave>(out var wave))
                {
                    wave.ValueRW = Shockwave.At(transform.ValueRO.Position.xy);
                }
            }
        }
    }
}
