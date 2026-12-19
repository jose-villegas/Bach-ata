using LunarDeploy.Combat;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Weapons
{
    internal class VolleyGuardTests
    {
        private const float Step = 1f / 60f;
        private static readonly float2 Corner = new(-4f, -7.5f);
        private World world;
        private EntityManager manager;
        private SystemHandle system;
        private Entity player;
        private Entity prefab;

        [SetUp]
        public void SetUp()
        {
            world = new World("VolleyGuardTests");
            manager = world.EntityManager;
            world.CreateSystem<EndFixedStepSimulationEntityCommandBufferSystem>();
            system = world.CreateSystem<EmitterSystem>();
            manager.CreateSingleton(new Playfield { HalfExtents = new float2(4.5f, 8f) });
            player = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform));
            manager.SetComponentData(player, At(Corner));
            manager.AddComponentData(player, new PlayerMovement { Speed = 9f, FocusSpeed = 3.5f, BoundsMargin = 0.5f });
            manager.AddComponentData(player, new CircleCollider { Radius = 0.12f });
            manager.AddComponentData(player, new VolleyGuard { Horizon = 0.4f, Reaction = 0.15f, Clearance = 0.05f });
            prefab = manager.CreateEntity(typeof(Prefab), typeof(EnemyBulletTag), typeof(LocalTransform), typeof(Velocity), typeof(Dead));
            manager.SetComponentEnabled<Dead>(prefab, false);
            manager.AddComponentData(prefab, new CircleCollider { Radius = 0.09f });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void SimultaneousFans_ShareTheSameEscape()
        {
            Formation(11.25f);
            var count = Tick();
            Assert.That(count, Is.InRange(3, 9));
            Assert.That(count % 3, Is.Zero);
            var options = DodgeOptions.Create(Corner, -Corner, 9f, 3.5f, 0.17f, 0.15f, 0.4f);
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            using var entities = bullets.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var bullet in entities)
            {
                options.Exclude(manager.GetComponentData<LocalTransform>(bullet).Position.xy,
                    manager.GetComponentData<Velocity>(bullet).Value, 0.09f);
            }

            Assert.That(options.Mask, Is.Not.Zero);
        }

        [Test]
        public void SafeFormation_FiresUnchanged()
        {
            Formation(30f);
            Assert.That(Tick(), Is.EqualTo(12));
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        public void ExistingThreats_CanCloseTheRightExit(bool bullet, bool dead)
        {
            Formation(30f);
            var obstacle = manager.Instantiate(prefab);
            if (!bullet)
            {
                manager.RemoveComponent<EnemyBulletTag>(obstacle);
                manager.AddComponent<EnemyTag>(obstacle);
            }

            manager.SetComponentData(obstacle, At(Corner + new float2(1.5f, 0f)));
            manager.SetComponentEnabled<Dead>(obstacle, dead);
            var emitted = Tick() - (bullet ? 1 : 0);
            Assert.That(emitted, dead ? Is.EqualTo(12) : Is.LessThan(12));
        }

        [Test]
        public void VisibleWormLinks_RestrictRoutesWithoutVelocity()
        {
            Formation(30f);
            var link = manager.CreateEntity(typeof(EnemyTag), typeof(Dead), typeof(LocalTransform), typeof(CircleCollider), typeof(LunarDeploy.Worms.WormLink));
            manager.SetComponentEnabled<Dead>(link, false);
            manager.SetComponentData(link, At(Corner + new float2(1.5f, 0f)));
            manager.SetComponentData(link, new CircleCollider { Radius = 0.2f });
            Assert.That(Tick(), Is.LessThan(12));
        }

        [Test]
        public void HeldVolley_SpendsIntervalWithoutPulseOrRotation()
        {
            var scout = Scout(45f, 0.8f);
            Assert.That(Tick(), Is.Zero);
            var gun = manager.GetComponentData<Emitter>(scout);
            Assert.That(gun.Timer, Is.EqualTo(1.4f - Step).Within(1e-5f));
            Assert.That(gun.SinceFired, Is.GreaterThan(1f));
            Assert.That(gun.VolleyAngle, Is.Zero);
            Assert.That(Tick(), Is.Zero);
        }

        [TestCase(0.35f, 4)]
        [TestCase(0.73f, 4)]
        [TestCase(0.80f, 1)]
        public void ExistingShot_MovesOneTickBeforeTheReactionWindow(float height, int expected)
        {
            // This bullet closes 0.05 this tick and 0.45 during the wait. Within 0.26
            // after that, no route remains to protect and the Scout fires normally.
            var incoming = manager.Instantiate(prefab);
            manager.SetComponentData(incoming, At(Corner + new float2(0f, height)));
            manager.SetComponentData(incoming, new Velocity { Value = new float2(0f, -3f) });
            Scout(45f, 0.8f);
            Assert.That(Tick(), Is.EqualTo(expected));
        }

        [TestCase(0, false, 3)]
        [TestCase(0, true, 3)]
        [TestCase(1, false, 12)]
        public void DisabledOrStress_LeavesVolleyIntact(int level, bool arena, int expected)
        {
            manager.CreateSingleton(new Stress { Level = level, Arena = arena });
            if (level == 0 && !arena)
            {
                manager.SetComponentData(player, default(VolleyGuard));
            }

            Scout(45f, 0.8f);
            Assert.That(Tick(), Is.EqualTo(expected));
        }

        private static LocalTransform At(float2 position)
        {
            return LocalTransform.FromPosition(new float3(position, 0f));
        }

        private void Formation(float first)
        {
            foreach (var angle in new[] { first, 33.75f, 56.25f, 78.75f })
            {
                Scout(angle, 2.4f);
            }
        }

        private Entity Scout(float degrees, float distance)
        {
            var origin = Corner + distance * new float2(math.cos(math.radians(degrees)), math.sin(math.radians(degrees)));
            var entity = manager.CreateEntity(typeof(Emitter), typeof(LocalTransform));
            manager.SetComponentData(entity, At(origin));
            manager.SetComponentData(entity, new Emitter
            {
                BulletPrefab = prefab,
                Count = 3,
                Interval = 1.4f,
                BulletSpeed = 5.5f,
                SpreadRadians = math.radians(20f),
                SpinRadians = math.radians(10f),
                SinceFired = 1f,
            });
            return entity;
        }

        private int Tick()
        {
            world.SetTime(new TimeData(1.0, Step));
            system.Update(world.Unmanaged);
            manager.CompleteAllTrackedJobs();
            world.GetExistingSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>().Update();
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            return bullets.CalculateEntityCount();
        }
    }
}
