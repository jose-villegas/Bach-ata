using BachAta.Effects;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Effects
{
    internal class SparkSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;

        [SetUp]
        public void SetUp()
        {
            world = new World("SparkSystemTest");
            entityManager = world.EntityManager;
            world.CreateSystem<EndSimulationEntityCommandBufferSystem>();
            system = world.CreateSystem<SparkSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_MidLife_MovesSlowsAndShrinks()
        {
            var spark = CreateSpark(life: 1f);

            Step(0.5f);

            var transform = entityManager.GetComponentData<LocalTransform>(spark);
            Assert.That(transform.Position.x, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(transform.Scale, Is.EqualTo(math.sqrt(0.5f)).Within(1e-4f));
            Assert.That(entityManager.GetComponentData<Spark>(spark).Velocity.x, Is.LessThan(10f));
        }

        [Test]
        public void Update_LifeRunsOut_Destroyed()
        {
            var spark = CreateSpark(life: 0.1f);

            Step(0.2f);

            Assert.That(entityManager.Exists(spark), Is.False);
        }

        private Entity CreateSpark(float life)
        {
            var spark = entityManager.CreateEntity(typeof(Spark), typeof(LocalTransform));
            entityManager.SetComponentData(spark, new Spark { Velocity = new float2(10f, 0f), Life = life, MaxLife = life, StartScale = 1f });
            entityManager.SetComponentData(spark, LocalTransform.Identity);
            return spark;
        }

        private void Step(float deltaTime)
        {
            world.SetTime(new TimeData(1.0, deltaTime));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            world.GetExistingSystemManaged<EndSimulationEntityCommandBufferSystem>().Update();
        }
    }
}
