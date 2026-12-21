using BachAta.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Effects
{
    /// <summary>
    /// Turns this step's <see cref="ExplosionEvent"/>s into rings of sparks (through the fixed-step
    /// command buffer, like every spawn) and adds their trauma to <see cref="ScreenShake"/>.
    /// Owns both singletons: it creates them, so producers only have to append. Runs as a job
    /// chained after the producers', so reading their events never stalls the main thread.
    /// Outside the gameplay group, after <see cref="GridSystem"/> (which also reads the events):
    /// it only consumes events, which are produced only in play, so running every step is safe.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    // After gameplay, which holds GridSystem: the grid reads this step's events before they are cleared.
    [UpdateAfter(typeof(GameplaySystemGroup))]
    public partial struct ExplosionSystem : ISystem
    {
        private uint steps;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            // No CreateEntity(typeof(...)): its params array is managed, which Burst rejects in
            // player builds (the editor silently falls back to managed code, so tests miss it).
            var effects = state.EntityManager.CreateEntity();
            state.EntityManager.AddComponent<ScreenShake>(effects);
            state.EntityManager.AddBuffer<ExplosionEvent>(effects);
            state.EntityManager.AddBuffer<ScorePopup>(effects);
            state.EntityManager.AddComponent<Shockwave>(effects);
            state.EntityManager.AddBuffer<ScarMark>(effects);
            state.EntityManager.AddBuffer<ScarLoop>(effects);
            state.RequireForUpdate<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            steps++;
            state.Dependency = new ExplodeJob
            {
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                Effects = SystemAPI.GetSingletonEntity<ScreenShake>(),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                Shake = SystemAPI.GetComponentLookup<ScreenShake>(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Random = Random.CreateFromIndex(steps),
            }.Schedule(state.Dependency);
        }

        [BurstCompile]
        private struct ExplodeJob : IJob
        {
            private const float SparkLife = 0.9f;

            public EntityCommandBuffer Commands;
            public Entity Effects;
            public BufferLookup<ExplosionEvent> Events;
            public ComponentLookup<ScreenShake> Shake;
            [Unity.Collections.ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public Random Random;

            public void Execute()
            {
                var events = Events[Effects];
                var shake = Shake.GetRefRW(Effects);
                foreach (var explosion in events)
                {
                    Burst(explosion);
                    shake.ValueRW.Trauma = math.min(1f, shake.ValueRO.Trauma + explosion.Explosion.Trauma);
                }

                events.Clear();
            }

            // Evenly spaced around a random start angle, each with its own speed and life, so rings don't look stamped.
            private void Burst(in ExplosionEvent explosion)
            {
                var spec = explosion.Explosion;
                var transform = Transforms[spec.SparkPrefab];
                transform.Position.xy = explosion.Position;
                var start = Random.NextFloat(2f * math.PI);
                for (var i = 0; i < spec.SparkCount; i++)
                {
                    var angle = start + i * (2f * math.PI / spec.SparkCount);
                    math.sincos(angle, out var sin, out var cos);
                    var life = SparkLife * Random.NextFloat(0.6f, 1f);
                    transform.Rotation = quaternion.RotateZ(angle);

                    var spark = Commands.Instantiate(spec.SparkPrefab);
                    Commands.SetComponent(spark, transform);
                    Commands.SetComponent(spark, new Spark
                    {
                        Velocity = new float2(cos, sin) * spec.SparkSpeed * Random.NextFloat(0.4f, 1f),
                        Life = life,
                        MaxLife = life,
                        StartScale = transform.Scale,
                    });
                }
            }
        }
    }
}
