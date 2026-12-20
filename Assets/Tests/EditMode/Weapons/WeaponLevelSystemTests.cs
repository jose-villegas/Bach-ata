using BachAta.Weapons;
using NUnit.Framework;
using Unity.Entities;

namespace BachAta.Tests.Weapons
{
    internal class WeaponLevelSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("WeaponLevelSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<WeaponLevelSystem>();

            player = entityManager.CreateEntity(typeof(Weapon), typeof(WeaponLevel));
            entityManager.SetComponentData(player, new Weapon { Count = 2, Interval = 0.08f });
            var levels = entityManager.AddBuffer<WeaponLevelStats>(player);
            levels.Add(new WeaponLevelStats { Count = 2, Interval = 0.08f });
            levels.Add(new WeaponLevelStats { Count = 5, SpreadRadians = 0.5f, Interval = 0.06f });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_LevelRaised_CopiesThatLevelIntoTheWeapon()
        {
            entityManager.SetComponentData(player, new WeaponLevel { Level = 1, Applied = 0 });

            Update();

            var weapon = entityManager.GetComponentData<Weapon>(player);
            Assert.That(weapon.Count, Is.EqualTo(5));
            Assert.That(weapon.SpreadRadians, Is.EqualTo(0.5f));
            Assert.That(weapon.Interval, Is.EqualTo(0.06f));
            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Applied, Is.EqualTo(1));
        }

        // The benchmark sets the weapon directly; an unchanged level must leave that alone.
        [Test]
        public void Update_LevelUnchanged_LeavesTheWeaponAlone()
        {
            entityManager.SetComponentData(player, new Weapon { Count = 64, Interval = 0.01f });

            Update();

            Assert.That(entityManager.GetComponentData<Weapon>(player).Count, Is.EqualTo(64));
        }

        // A level past the table (a shrunk table, a bad value) must clamp, never index out of range.
        [Test]
        public void Update_LevelAboveTheTable_ClampsToTheTop()
        {
            entityManager.SetComponentData(player, new WeaponLevel { Level = 5, Applied = 0 });

            Update();

            Assert.That(entityManager.GetComponentData<Weapon>(player).Count, Is.EqualTo(5));
            Assert.That(entityManager.GetComponentData<WeaponLevel>(player).Applied, Is.EqualTo(1));
        }

        private void Update()
        {
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }
    }
}
