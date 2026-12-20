using BachAta.Combat;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Simulation
{
    /// <summary>
    /// Moves every entity with a <see cref="Velocity"/> and marks it <see cref="Dead"/> once it leaves
    /// the playfield. One pass: the bounds check reuses the position the move just wrote.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    public partial struct MovementSystem : ISystem
    {
        /// <summary>How far outside the edge enemies enter (top, or the sides for flank waves).</summary>
        internal const float SpawnOffset = 1f;

        // Must clear SpawnOffset, or a new enemy is culled the moment it enters.
        internal const float CullMargin = 2f;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new MoveJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                Limit = SystemAPI.GetSingleton<Playfield>().HalfExtents + CullMargin,
            }.ScheduleParallel();
        }

        [BurstCompile]
        // An EnabledRefRW<Dead> parameter alone would match only entities where Dead is already enabled.
        [WithPresent(typeof(Dead))]
        private partial struct MoveJob : IJobEntity
        {
            public float DeltaTime;
            public float2 Limit;

            private void Execute(ref LocalTransform transform, in Velocity velocity, EnabledRefRW<Dead> dead)
            {
                transform.Position.xy += velocity.Value * DeltaTime;
                if (math.any(math.abs(transform.Position.xy) > Limit))
                {
                    dead.ValueRW = true;
                }
            }
        }
    }
}
