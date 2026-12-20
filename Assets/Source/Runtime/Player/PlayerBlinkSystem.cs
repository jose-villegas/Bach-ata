using BachAta.Rendering;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Player
{
    /// <summary>
    /// The player flashes while invulnerable, so the i-frames after a hit or a respawn are visible.
    /// Driven by the time remaining, so it always ends on visible; outside play (the timer is
    /// frozen) the ship stays shown.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(InstancedSpriteRenderSystem))]
    public partial struct PlayerBlinkSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var playing = !SystemAPI.TryGetSingleton<GameState>(out var game) || game.Phase == GamePhase.Playing;
            new BlinkJob { Playing = playing }.Schedule();
        }

        /// <summary>Hidden for the second half of each blink period, counting down from the end of the window.</summary>
        internal static bool IsHidden(float remaining, float interval)
        {
            return remaining > 0f && interval > 0f && math.frac(remaining / (2f * interval)) >= 0.5f;
        }

        [BurstCompile]
        [WithPresent(typeof(SpriteHidden))]
        private partial struct BlinkJob : IJobEntity
        {
            public bool Playing;

            private void Execute(in Invulnerability invulnerability, EnabledRefRW<SpriteHidden> hidden)
            {
                hidden.ValueRW = Playing && IsHidden(invulnerability.Remaining, invulnerability.BlinkInterval);
            }
        }
    }
}
