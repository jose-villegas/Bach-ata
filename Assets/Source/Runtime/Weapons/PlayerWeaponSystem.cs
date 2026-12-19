using LunarDeploy.Input;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Weapons
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(PlayerMovementSystem))]
    public partial struct PlayerWeaponSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PlayerInput>();
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingleton<Stress>(out var stress);
            new FireJob
            {
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                PrefabTransforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Firing = SystemAPI.GetSingleton<PlayerInput>().Fire || stress.IsActive,
                DeltaTime = SystemAPI.Time.DeltaTime,
                Multiplier = stress.Multiplier,
            }.Schedule();
        }

        [BurstCompile]
        [WithAll(typeof(PlayerTag))]
        [WithNone(typeof(Cruising))]
        private partial struct FireJob : IJobEntity
        {
            private const float Up = math.PI / 2f;

            public EntityCommandBuffer Commands;
            [ReadOnly] public ComponentLookup<LocalTransform> PrefabTransforms;
            public bool Firing;
            public float DeltaTime;
            public int Multiplier;

            private void Execute(ref Weapon weapon, in LocalTransform transform)
            {
                weapon.Timer -= DeltaTime;
                if (!Firing || weapon.Timer > 0f)
                {
                    return;
                }

                weapon.Timer = weapon.Interval;

                var bulletTransform = PrefabTransforms[weapon.BulletPrefab];
                bulletTransform.Position.xy = transform.Position.xy + new float2(0f, weapon.MuzzleOffset);

                var prefabRotation = bulletTransform.Rotation;
                var count = weapon.Count * Multiplier;
                for (var i = 0; i < count; i++)
                {
                    var offset = EmitterPatterns.FanOffset(i, count, weapon.SpreadRadians);
                    math.sincos(Up + offset, out var sin, out var cos);

                    // Turned to its heading, so a spread shot's tracer trails behind it, not straight down.
                    bulletTransform.Rotation = math.mul(quaternion.RotateZ(offset), prefabRotation);
                    var bullet = Commands.Instantiate(weapon.BulletPrefab);
                    Commands.SetComponent(bullet, bulletTransform);
                    Commands.SetComponent(bullet, new Velocity { Value = new float2(cos, sin) * weapon.BulletSpeed });
                }
            }
        }
    }
}
