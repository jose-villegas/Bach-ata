using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;

namespace BachAta.Combat
{
    /// <summary>
    /// The step's single destroy point: every entity marked <see cref="Dead"/> is destroyed in one
    /// batched command, played back with the step's spawns by the fixed-step command buffer.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup), OrderLast = true)]
    public partial struct DeathSystem : ISystem
    {
        private EntityQuery deadQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            deadQuery = SystemAPI.QueryBuilder().WithAll<Dead>().Build();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged)
                .DestroyEntity(deadQuery, EntityQueryCaptureMode.AtPlayback);
        }
    }
}
