using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Effects
{
    /// <summary>
    /// Moves, slows and shrinks sparks, and destroys them when their life runs out. Runs every
    /// frame outside the gameplay group, so the burst from a final death plays out over the
    /// result screen instead of freezing with the round.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct SparkSystem : ISystem
    {
        // Velocity keeps this fraction per second: fast pop, quick settle.
        private const float DragPerSecond = 0.02f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<EndSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var deltaTime = SystemAPI.Time.DeltaTime;
            new SparkJob
            {
                Commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged)
                    .AsParallelWriter(),
                DeltaTime = deltaTime,
                Drag = math.pow(DragPerSecond, deltaTime),
            }.ScheduleParallel();
        }

        [BurstCompile]
        private partial struct SparkJob : IJobEntity
        {
            public EntityCommandBuffer.ParallelWriter Commands;
            public float DeltaTime;
            public float Drag;

            private void Execute([ChunkIndexInQuery] int sortKey, Entity entity, ref Spark spark, ref LocalTransform transform)
            {
                spark.Life -= DeltaTime;
                if (spark.Life <= 0f)
                {
                    Commands.DestroyEntity(sortKey, entity);
                    return;
                }

                transform.Position.xy += spark.Velocity * DeltaTime;
                spark.Velocity *= Drag;
                // Square root: stays near full size for most of its flight, then collapses.
                transform.Scale = spark.StartScale * math.sqrt(spark.Life / spark.MaxLife);
            }
        }
    }
}
