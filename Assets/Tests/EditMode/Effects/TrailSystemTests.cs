using BachAta.Combat;
using BachAta.Effects;
using BachAta.Looms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Effects
{
    internal class TrailSystemTests
    {
        private const float Step = 1f / 60f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity sparkPrefab;
        private Entity mover;

        [SetUp]
        public void SetUp()
        {
            world = new World("TrailSystemTest");
            entityManager = world.EntityManager;
            world.CreateSystem<EndFixedStepSimulationEntityCommandBufferSystem>();
            system = world.CreateSystem<TrailSystem>();

            sparkPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(Spark), typeof(LocalTransform));
            entityManager.SetComponentData(sparkPrefab, LocalTransform.FromScale(2f));

            // No spread, so every spark flies exactly backward.
            mover = entityManager.CreateEntity(typeof(Trail), typeof(Explosion), typeof(LocalTransform));
            entityManager.SetComponentData(mover, new Trail { Spacing = 0.1f, Speed = 2f, Life = 1f, Scale = 0.5f });
            entityManager.SetComponentData(mover, new Explosion { SparkPrefab = sparkPrefab });
            entityManager.SetComponentData(mover, LocalTransform.Identity);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Sheds_CarriesTheRemainderToTheNextStep()
        {
            var travelled = 0f;

            Assert.That(TrailSystem.Sheds(ref travelled, 0.25f, 0.1f), Is.EqualTo(2));
            Assert.That(travelled, Is.EqualTo(0.05f).Within(1e-5f));
            Assert.That(TrailSystem.Sheds(ref travelled, 0.06f, 0.1f), Is.EqualTo(1), "the remainder counts");
        }

        [Test]
        public void Sheds_LongStep_CappedBurst()
        {
            var travelled = 0f;

            Assert.That(TrailSystem.Sheds(ref travelled, 5f, 0.1f), Is.EqualTo(8));
        }

        [Test]
        public void Warm_NoRamp_AlwaysFull()
        {
            Assert.That(TrailSystem.Warm(0f, 0f, 0f, Step), Is.EqualTo(1f));
        }

        [Test]
        public void Warm_SustainedStress_BuildsOverTheRamp_CoolsTwiceAsFast()
        {
            var heat = 0f;
            heat = TrailSystem.Warm(heat, 5f, 1f, 0.25f);
            Assert.That(heat, Is.EqualTo(0.25f).Within(1e-5f), "a quarter of the ramp, a quarter of the heat");

            heat = TrailSystem.Warm(1f, 0f, 1f, 0.25f);
            Assert.That(heat, Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void Update_LoomShedsAcrossTheDiamondAndThreadUntilItBreaks()
        {
            entityManager.AddComponent<Dead>(mover);
            entityManager.SetComponentEnabled<Dead>(mover, false);
            entityManager.AddComponentData(mover, new LoomFold
            {
                Side = -1f, Width = 4f, Age = 2f,
                Settings = new LoomSettings { CoreRadius = 0.5f, HalfThickness = 0.075f, Warning = 1f }
            });
            Tick();
            MoveTo(new float2(0f, -0.25f));
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(8));
            var onDiamond = 0;
            var outer = 0;
            foreach (var spark in sparks)
            {
                var position = entityManager.GetComponentData<LocalTransform>(spark).Position;
                Assert.That(position.x, Is.InRange(-3.5f, 0.5f));
                onDiamond += position.x >= -0.5f ? 1 : 0;
                outer += position.x < -2.5f ? 1 : 0;
            }

            Assert.That(onDiamond, Is.EqualTo(2));
            Assert.That(outer, Is.EqualTo(2));
            entityManager.SetComponentEnabled<Dead>(mover, true);
            MoveTo(new float2(0f, -0.5f));
            Tick();
            using var after = Sparks();
            Assert.That(after.Length, Is.EqualTo(sparks.Length));
        }

        [Test]
        public void Update_Offset_ShedsFromTheExhaustNotTheCentre()
        {
            var trail = entityManager.GetComponentData<Trail>(mover);
            trail.Offset = new float2(0f, -1f);
            entityManager.SetComponentData(mover, trail);

            Tick();
            MoveTo(new float2(0.55f, 0f));
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.GreaterThan(0));
            Assert.That(entityManager.GetComponentData<LocalTransform>(sparks[0]).Position.y, Is.EqualTo(-1f).Within(1e-4f));
        }

        [Test]
        public void Update_WithRamp_ATapShedsLessThanFullHeat()
        {
            var trail = entityManager.GetComponentData<Trail>(mover);
            trail.RampSeconds = 1f;
            trail.FullStressSpeed = 10f;
            entityManager.SetComponentData(mover, trail);

            Tick();
            MoveTo(new float2(0.55f, 0f));
            Tick();

            // Without a ramp this step sheds 5; one step into a 1 s ramp is a wisp.
            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_Moving_ShedsSmallerSparksBehindAlongThePath()
        {
            Tick();
            MoveTo(new float2(0.55f, 0f));
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(5));
            foreach (var entity in sparks)
            {
                var transform = entityManager.GetComponentData<LocalTransform>(entity);
                Assert.That(entityManager.GetComponentData<Spark>(entity).Velocity.x, Is.LessThan(0f), "kicked backward");
                Assert.That(transform.Position.x, Is.InRange(0f, 0.55f), "laid along the step's path");
                Assert.That(transform.Scale, Is.EqualTo(1f), "prefab scale × trail scale");
            }
        }

        [Test]
        public void Update_Standing_ShedsNothingWithoutCruise()
        {
            Tick();
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_StandingWithCruise_ShedsDownward()
        {
            var trail = entityManager.GetComponentData<Trail>(mover);
            trail.Cruise = 12f;
            entityManager.SetComponentData(mover, trail);

            Tick();
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(2));
            Assert.That(entityManager.GetComponentData<Spark>(sparks[0]).Velocity.y, Is.LessThan(0f));
        }

        [Test]
        public void Update_StartingToMove_KickAddsAPuff()
        {
            var trail = entityManager.GetComponentData<Trail>(mover);
            trail.Kick = 1f;
            entityManager.SetComponentData(mover, trail);

            Tick();
            MoveTo(new float2(0.05f, 0f));
            Tick();

            // 0.05 travelled plus a kick of 1 spark per unit/s: 0 to 3 units/s is 3 more.
            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(3));
        }

        [Test]
        public void Update_FirstStepOrJump_ShedsNothing()
        {
            MoveTo(new float2(0.5f, 0f));
            Tick();
            MoveTo(new float2(5f, 0f));
            Tick();

            using var sparks = Sparks();
            Assert.That(sparks.Length, Is.EqualTo(0), "a spawn or respawn leaves no streak");
        }

        private NativeArray<Entity> Sparks()
        {
            using var query = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Spark>());
            return query.ToEntityArray(Allocator.Temp);
        }

        private void MoveTo(float2 position)
        {
            entityManager.SetComponentData(mover, LocalTransform.FromPosition(new float3(position, 0f)));
        }

        private void Tick()
        {
            world.SetTime(new TimeData(1.0, Step));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            world.GetExistingSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>().Update();
        }
    }
}
