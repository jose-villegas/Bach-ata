using BachAta.Combat;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Simulation
{
    internal class MovementSystemTests
    {
        private const float DeltaTime = 0.1f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;

        [SetUp]
        public void SetUp()
        {
            world = new World("MovementSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<MovementSystem>();

            entityManager.CreateSingleton(new Playfield { HalfExtents = new float2(5f, 8f) });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_WithVelocity_MovesByVelocityTimesDeltaTime()
        {
            var entity = SpawnAt(float2.zero, new float2(3f, -2f));

            Step();

            var position = entityManager.GetComponentData<LocalTransform>(entity).Position.xy;
            Assert.That(position.x, Is.EqualTo(0.3f).Within(1e-5f));
            Assert.That(position.y, Is.EqualTo(-0.2f).Within(1e-5f));
        }

        // Regression: an EnabledRefRW<Dead> parameter alone only matches entities whose Dead is
        // already enabled. Without [WithPresent(typeof(Dead))] this job silently skips every live
        // (Dead disabled) entity and nothing is ever culled.
        [Test]
        public void Update_LiveEntityOutsidePlayfieldPlusMargin_MarksDead()
        {
            var entity = SpawnAt(new float2(0f, 20f));

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(entity), Is.True);
        }

        [Test]
        public void Update_LiveEntityInsidePlayfieldPlusMargin_StaysAlive()
        {
            var entity = SpawnAt(new float2(0f, 6f));

            Step();

            Assert.That(entityManager.IsComponentEnabled<Dead>(entity), Is.False);
        }

        private Entity SpawnAt(float2 position, float2 velocity = default)
        {
            var entity = entityManager.CreateEntity(typeof(LocalTransform), typeof(Velocity), typeof(Dead));
            entityManager.SetComponentData(entity, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(entity, new Velocity { Value = velocity });
            entityManager.SetComponentEnabled<Dead>(entity, false);
            return entity;
        }

        private void Step()
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
