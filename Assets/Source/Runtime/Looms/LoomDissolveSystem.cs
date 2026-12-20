using BachAta.Combat;
using BachAta.Effects;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Looms
{
    // A snapshot keeps the death position and dash pattern, with no live fold, collider or grid pull.
    internal struct LoomDissolve : IComponentData
    {
        public LoomFold Fold;
        public float Age;

        internal readonly float Cleared => Fold.VisibleLength * (Age / Fold.Settings.DissolveSeconds);
    }

    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(GridSystem))]
    [UpdateBefore(typeof(DeathSystem))]
    public partial struct LoomDissolveSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate(SystemAPI.QueryBuilder().WithAny<LoomFold, LoomDissolve>().Build());
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            new BreakJob
            {
                Commands = commands,
                GridEntity = SystemAPI.TryGetSingletonEntity<Grid>(out var grid) ? grid : Entity.Null,
                Grids = SystemAPI.GetComponentLookup<Grid>(true),
                Velocities = SystemAPI.GetBufferLookup<GridVelocity>(),
            }.Schedule();
            new FadeJob { Commands = commands, DeltaTime = SystemAPI.Time.DeltaTime }.Schedule();
        }

        [BurstCompile]
        [WithAll(typeof(Dead))]
        private partial struct BreakJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            public Entity GridEntity;
            [ReadOnly] public ComponentLookup<Grid> Grids;
            public BufferLookup<GridVelocity> Velocities;

            private void Execute(in LoomFold fold)
            {
                if (!fold.CanBreak)
                {
                    return;
                }

                if (fold.Settings.DissolveSeconds > 0f)
                {
                    Commands.AddComponent(Commands.CreateEntity(), new LoomDissolve { Fold = fold });
                }

                if (fold.Settings.ReleaseKick > 0f && Velocities.HasBuffer(GridEntity))
                {
                    Release(fold, Grids[GridEntity], Velocities[GridEntity]);
                }
            }

            // Kick the two banks once. The existing springs carry the crests away from the broken thread.
            private static void Release(in LoomFold fold, in Grid grid, DynamicBuffer<GridVelocity> velocities)
            {
                var row = grid.ToGrid(fold.Centre).y;
                var reach = fold.Settings.PullRadius / grid.Spacing;
                var first = math.max(0, (int)math.ceil(row - reach));
                var last = math.min(grid.Rows - 1, (int)math.floor(row + reach));
                for (var i = first * grid.Columns; i < (last + 1) * grid.Columns; i++)
                {
                    var point = grid.Rest(i) - new float2(0f, grid.Scroll);
                    velocities.ElementAt(i).Value.y += fold.Kick(point);
                }
            }
        }

        [BurstCompile]
        private partial struct FadeJob : IJobEntity
        {
            public EntityCommandBuffer Commands;
            public float DeltaTime;

            private void Execute(Entity entity, ref LoomDissolve dissolve)
            {
                dissolve.Age += DeltaTime;
                if (dissolve.Age >= dissolve.Fold.Settings.DissolveSeconds)
                {
                    Commands.DestroyEntity(entity);
                }
            }
        }
    }
}
