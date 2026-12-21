using BachAta.Combat;
using BachAta.Effects;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Looms
{
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateBefore(typeof(EmitterSystem))]
    public partial struct LoomSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<LoomFold>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingletonEntity<Shockwave>(out var wave);
            new SweepJob
            {
                Waves = SystemAPI.GetComponentLookup<Shockwave>(true),
                Wave = wave,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        [BurstCompile]
        [WithPresent(typeof(Dead))]
        private partial struct SweepJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public Entity Wave;
            public float DeltaTime;

            private void Execute(ref LoomFold fold, ref LocalTransform transform, ref CircleCollider collider, EnabledRefRW<Dead> dead)
            {
                fold.Age += DeltaTime;
                var wave = Waves.HasComponent(Wave) ? Waves[Wave] : default;
                if (fold.Age >= fold.Settings.Warning + fold.Settings.Sweep || (wave.Active && !wave.Entrance))
                {
                    dead.ValueRW = true;
                    return;
                }

                fold.Centre.y -= fold.Speed * math.clamp(fold.Age - fold.Settings.Warning, 0f, DeltaTime);
                transform.Position.xy = fold.Centre;
                transform.Scale = fold.SpriteScale;
                collider.Radius = fold.Radius;
            }
        }
    }
}
