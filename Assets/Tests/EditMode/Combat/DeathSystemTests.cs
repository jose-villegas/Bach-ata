using BachAta.Combat;
using NUnit.Framework;
using Unity.Entities;

namespace BachAta.Tests.Combat
{
    internal class DeathSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private EndFixedStepSimulationEntityCommandBufferSystem ecbSystem;

        [SetUp]
        public void SetUp()
        {
            world = new World("DeathSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<DeathSystem>();
            ecbSystem = world.GetOrCreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_DeadEnabled_DestroysEntity()
        {
            var entity = entityManager.CreateEntity(typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(entity, true);

            Step();

            Assert.That(entityManager.Exists(entity), Is.False);
        }

        [Test]
        public void Update_DeadPresentButDisabled_LeavesEntityAlive()
        {
            var entity = entityManager.CreateEntity(typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(entity, false);

            Step();

            Assert.That(entityManager.Exists(entity), Is.True);
        }

        private void Step()
        {
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            ecbSystem.Update();
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
