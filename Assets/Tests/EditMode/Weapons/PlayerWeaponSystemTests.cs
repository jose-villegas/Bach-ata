using LunarDeploy.Input;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Weapons
{
    internal class PlayerWeaponSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private EndFixedStepSimulationEntityCommandBufferSystem commands;
        private Entity player;
        private Entity bulletPrefab;

        [SetUp]
        public void SetUp()
        {
            world = new World("PlayerWeaponSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<PlayerWeaponSystem>();
            commands = world.CreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();

            entityManager.CreateSingleton(new PlayerInput { Fire = true });
            bulletPrefab = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(Velocity));
            entityManager.SetComponentData(bulletPrefab, LocalTransform.Identity);
            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(Weapon), typeof(LocalTransform));
            entityManager.SetComponentData(player, LocalTransform.Identity);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_ASpreadShot_TurnsEachBulletToItsHeading()
        {
            entityManager.SetComponentData(player, new Weapon { BulletPrefab = bulletPrefab, Count = 5, SpreadRadians = 0.6f, BulletSpeed = 10f, Interval = 1f });

            Update();

            var query = entityManager.CreateEntityQuery(typeof(Velocity), typeof(LocalTransform));
            using var velocities = query.ToComponentDataArray<Velocity>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            Assert.That(velocities.Length, Is.EqualTo(5));
            var angled = 0;
            for (var i = 0; i < velocities.Length; i++)
            {
                var facing = math.mul(transforms[i].Rotation, new float3(0f, 1f, 0f)).xy;
                var heading = math.normalize(velocities[i].Value);
                Assert.That(math.dot(facing, heading), Is.GreaterThan(0.9999f), "its sprite's up is the way it flies");
                angled += math.abs(heading.x) > 0.01f ? 1 : 0;
            }

            Assert.That(angled, Is.EqualTo(4), "all but the middle one fly at an angle");
        }

        private void Update()
        {
            world.SetTime(new TimeData(0f, 1f / 60f));
            system.Update(world.Unmanaged);
            commands.Update();
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
