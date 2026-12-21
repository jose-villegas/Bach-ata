using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Player;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;

namespace BachAta.Rules
{
    /// <summary>Advances the round clock and ends the round in victory once the win conditions are met.</summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerLifeSystem))]
    [UpdateBefore(typeof(DeathSystem))]
    public partial struct GameRulesSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingleton<Stress>(out var stress);
            new RulesJob { DeltaTime = SystemAPI.Time.DeltaTime, CanWin = !stress.IsActive }.Schedule();
        }

        [BurstCompile]
        private partial struct RulesJob : IJobEntity
        {
            public float DeltaTime;

            // Off under stress, so a benchmark run is not cut short by a victory.
            public bool CanWin;

            private void Execute(ref GameState gameState, in WinRules rules, in DynamicBuffer<WinConditionElement> conditions)
            {
                // Game over earlier in this step wins over a victory in the same step.
                if (!gameState.IsPlaying)
                {
                    return;
                }

                gameState.ElapsedSeconds += DeltaTime;
                if (CanWin && gameState.Objective == BossGoal.None && WinConditions.AreMet(rules.Mode, conditions, gameState))
                {
                    gameState.Phase = GamePhase.Victory;
                }
            }
        }
    }
}
