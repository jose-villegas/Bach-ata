using BachAta.Combat;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rendering;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Pickups
{
    // Runs the real systems through the sorted gameplay group, so it pins their order, not just each one.
    internal class PickupOrderTests
    {
        private World world;
        private EntityManager entityManager;
        private GameplaySystemGroup group;
        private Entity gameState;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("HealBeforeHitTest");
            entityManager = world.EntityManager;
            group = world.GetOrCreateSystemManaged<GameplaySystemGroup>();
            group.AddSystemToUpdateList(world.CreateSystem<CollisionSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<PlayerLifeSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<PickupSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<WeaponLevelSystem>());
            group.SortSystems();

            gameState = entityManager.CreateSingleton(new GameState { Lives = 3 });

            player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health), typeof(Invulnerability), typeof(PlayerSpawn), typeof(Weapon), typeof(WeaponLevel));
            var levels = entityManager.AddBuffer<WeaponLevelStats>(player);
            levels.Add(new WeaponLevelStats { Count = 2 });
            levels.Add(new WeaponLevelStats { Count = 3 });
            entityManager.SetComponentData(player, LocalTransform.Identity);
            entityManager.SetComponentData(player, new CircleCollider { Radius = 0.3f });
            entityManager.SetComponentData(player, new Health { Value = 1, Max = 3 });
            entityManager.SetComponentData(player, new Invulnerability { OnHit = 1f, OnRespawn = 2f });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_HealAndFatalHitOnTheSameStep_HealLandsFirstAndTheShipSurvives()
        {
            CreateHealthPickup();
            CreateEnemyBullet(damage: 1);

            world.SetTime(new TimeData(0.1, 0.1f));
            group.Update();
            entityManager.CompleteAllTrackedJobs();

            Assert.That(entityManager.GetComponentData<GameState>(gameState).Lives, Is.EqualTo(3), "no life lost");
            Assert.That(entityManager.GetComponentData<Health>(player).Value, Is.EqualTo(1), "1 + 1 heal - 1 hit");
        }

        [Test]
        public void Update_PowerPickup_ChangesTheGunOnTheSameStep()
        {
            CreatePickup(PickupKind.Power);

            Step();

            Assert.That(entityManager.GetComponentData<Weapon>(player).Count, Is.EqualTo(3));
        }

        private void Step()
        {
            world.SetTime(new TimeData(0.1, 0.1f));
            group.Update();
            entityManager.CompleteAllTrackedJobs();
        }

        private void CreateHealthPickup()
        {
            CreatePickup(PickupKind.Health);
        }

        private void CreatePickup(PickupKind kind)
        {
            var pickup = entityManager.CreateEntity(typeof(Pickup), typeof(LocalTransform), typeof(CircleCollider), typeof(Dead), typeof(SpriteHidden));
            entityManager.SetComponentData(pickup, new Pickup { Kind = kind, Amount = 1, Life = 3f, BlinkFrom = 1f, BlinkInterval = 0.08f });
            entityManager.SetComponentData(pickup, LocalTransform.Identity);
            entityManager.SetComponentData(pickup, new CircleCollider { Radius = 0.4f });
            entityManager.SetComponentEnabled<Dead>(pickup, false);
            entityManager.SetComponentEnabled<SpriteHidden>(pickup, false);
        }

        private void CreateEnemyBullet(int damage)
        {
            var bullet = entityManager.CreateEntity(typeof(EnemyBulletTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
            entityManager.SetComponentData(bullet, LocalTransform.Identity);
            entityManager.SetComponentData(bullet, new CircleCollider { Radius = 0.1f });
            entityManager.SetComponentData(bullet, new ContactDamage { Value = damage });
            entityManager.SetComponentEnabled<Dead>(bullet, false);
        }
    }
}
