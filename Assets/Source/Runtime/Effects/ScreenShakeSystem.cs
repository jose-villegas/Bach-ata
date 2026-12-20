using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Effects
{
    /// <summary>Trauma fades every frame, round over or not, so a shake always settles.</summary>
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial struct ScreenShakeSystem : ISystem
    {
        private const float DecayPerSecond = 1.5f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ScreenShake>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var shake = SystemAPI.GetSingletonRW<ScreenShake>();
            shake.ValueRW.Trauma = math.max(0f, shake.ValueRO.Trauma - DecayPerSecond * SystemAPI.Time.DeltaTime);
        }
    }
}
