using LunarDeploy.Combat;
using LunarDeploy.Effects;
using LunarDeploy.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

namespace LunarDeploy.Player
{
    /// <summary>
    /// A shield that ran dry leaves its outline on the grid where the ship was, again and again,
    /// <see cref="Shield.BreakInterval"/> apart and each <see cref="Shield.BreakGrowth"/> bigger than
    /// the last, so its loss spreads out from the ship.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    public partial struct ShieldBreakSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<ScreenShake>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Read and written here on the main thread, while other systems' jobs may still hold them.
            state.EntityManager.CompleteDependencyBeforeRO<GameState>();
            state.EntityManager.CompleteDependencyBeforeRW<ScarMark>();
            var effects = SystemAPI.GetSingletonEntity<ScreenShake>();
            if (!SystemAPI.HasBuffer<ScarMark>(effects))
            {
                return;
            }

            var now = SystemAPI.GetSingleton<GameState>().ElapsedSeconds;
            var marks = SystemAPI.GetBuffer<ScarMark>(effects);
            foreach (var (shield, scar) in SystemAPI.Query<RefRW<Shield>, RefRO<ShieldScar>>())
            {
                while (shield.ValueRO.BreakScarsLeft > 0)
                {
                    var index = shield.ValueRO.BreakScars - shield.ValueRO.BreakScarsLeft;
                    if (now < shield.ValueRO.BrokeAt + index * shield.ValueRO.BreakInterval)
                    {
                        break;
                    }

                    var transform = LocalTransform.FromPositionRotationScale(
                        new Unity.Mathematics.float3(shield.ValueRO.BrokeWhere, 0f),
                        shield.ValueRO.BrokeRotation,
                        ShieldMath.BreakScale(shield.ValueRO, index));
                    ScarMark.Post(marks, new DeathScar { Shape = scar.ValueRO.Shape, Color = scar.ValueRO.Color }, transform);
                    shield.ValueRW.BreakScarsLeft--;
                }
            }
        }
    }
}
