using BachAta.Combat;
using BachAta.Effects;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Effects
{
    internal class ExplosionSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle explosions;
        private Entity sparkPrefab;

        [SetUp]
        public void SetUp()
        {
            world = new World("ExplosionSystemTest");
            entityManager = world.EntityManager;
            world.CreateSystem<EndFixedStepSimulationEntityCommandBufferSystem>();
            explosions = world.CreateSystem<ExplosionSystem>();

            sparkPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(Spark), typeof(Velocity), typeof(Dead), typeof(LocalTransform));
            entityManager.SetComponentData(sparkPrefab, LocalTransform.FromScale(0.5f));
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_OneEvent_SpawnsSparkCountSparksAndClearsEvents()
        {
            AddEvent(new float2(1f, 2f), sparks: 12, trauma: 0.3f);

            Step();

            using var sparks = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Spark>()).ToEntityArray(Allocator.Temp);
            Assert.That(sparks.Length, Is.EqualTo(12));
            Assert.That(entityManager.GetComponentData<LocalTransform>(sparks[0]).Position.xy, Is.EqualTo(new float2(1f, 2f)));
            Assert.That(Events().Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_Events_AddTraumaClampedToOne()
        {
            AddEvent(float2.zero, sparks: 1, trauma: 0.7f);
            AddEvent(float2.zero, sparks: 1, trauma: 0.7f);

            Step();

            using var shake = entityManager.CreateEntityQuery(ComponentType.ReadOnly<ScreenShake>());
            Assert.That(shake.GetSingleton<ScreenShake>().Trauma, Is.EqualTo(1f));
        }

        private void AddEvent(float2 position, int sparks, float trauma)
        {
            Events().Add(new ExplosionEvent
            {
                Position = position,
                Explosion = new Explosion { SparkPrefab = sparkPrefab, SparkCount = sparks, SparkSpeed = 5f, Trauma = trauma },
            });
        }

        private DynamicBuffer<ExplosionEvent> Events()
        {
            using var query = entityManager.CreateEntityQuery(typeof(ExplosionEvent));
            return entityManager.GetBuffer<ExplosionEvent>(query.GetSingletonEntity());
        }

        private void Step()
        {
            world.SetTime(new TimeData(1.0, 1f / 60f));
            explosions.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            world.GetExistingSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>().Update();
        }
    }
}
