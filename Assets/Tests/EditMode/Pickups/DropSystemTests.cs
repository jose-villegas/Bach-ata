using LunarDeploy.Combat;
using LunarDeploy.Pickups;
using LunarDeploy.Rules;
using LunarDeploy.Simulation;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Tests.Pickups
{
    internal class DropSystemTests
    {
        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity healthPrefab;
        private Entity powerPrefab;

        [SetUp]
        public void SetUp()
        {
            world = new World("DropSystemTest");
            entityManager = world.EntityManager;
            world.CreateSystem<EndFixedStepSimulationEntityCommandBufferSystem>();
            system = world.CreateSystem<DropSystem>();
            entityManager.CreateSingleton(new GameState());
            entityManager.CreateSingleton(new WinRules { PowerDropCooldown = 20f, MaxPickups = 3 });

            healthPrefab = CreatePrefab(PickupKind.Health);
            powerPrefab = CreatePrefab(PickupKind.Power);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [TestCase(0.05f, PickupKind.Health)]
        [TestCase(0.1f, PickupKind.Power, TestName = "Pick_RollAtTheHealthChance_IsPower")]
        [TestCase(0.15f, PickupKind.Power)]
        [TestCase(0.25f, PickupKind.Shield)]
        public void Pick_RollBelowEachChance_PicksThatPickup(float roll, PickupKind expected)
        {
            var drop = new Drop { HealthPrefab = healthPrefab, HealthChance = 0.1f, PowerPrefab = powerPrefab, PowerChance = 0.1f, ShieldPrefab = CreatePrefab(PickupKind.Shield), ShieldChance = 0.1f };

            var picked = DropSystem.Pick(drop, roll);

            Assert.That(entityManager.GetComponentData<Pickup>(picked).Kind, Is.EqualTo(expected));
        }

        [Test]
        public void Pick_RollAboveBothChances_PicksNothing()
        {
            var drop = new Drop { HealthPrefab = healthPrefab, HealthChance = 0.1f, PowerPrefab = powerPrefab, PowerChance = 0.1f };

            Assert.That(DropSystem.Pick(drop, 0.5f), Is.EqualTo(Entity.Null));
        }

        [Test]
        public void Update_KilledEnemyThatAlwaysDrops_LeavesAPickupWhereItDied()
        {
            CreateEnemy(new float2(2f, 3f), health: 0);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(query.GetSingleton<LocalTransform>().Position.xy, Is.EqualTo(new float2(2f, 3f)));
        }

        // Dead with health left means it flew off the screen, not that it was shot down.
        [Test]
        public void Update_CulledEnemy_DropsNothing()
        {
            CreateEnemy(new float2(2f, 3f), health: 2);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(0));
        }

        // Pacing: two power drops in one step, and only the first gets through the cooldown.
        [Test]
        public void Update_TwoPowerDropsWithinTheCooldown_OnlyTheFirstDrops()
        {
            CreateEnemy(new float2(0f, 0f), health: 0, healthChance: 0f, powerChance: 1f);
            CreateEnemy(new float2(3f, 0f), health: 0, healthChance: 0f, powerChance: 1f);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            using var state = entityManager.CreateEntityQuery(typeof(GameState));
            Assert.That(state.GetSingleton<GameState>().NextPowerDropAt, Is.EqualTo(20f));
        }

        [Test]
        public void Update_ThreePickupsOfAnyKindOnTheBoard_NoMoreDrop()
        {
            foreach (var prefab in new[] { healthPrefab, powerPrefab, CreatePrefab(PickupKind.Shield) })
            {
                var onBoard = entityManager.Instantiate(prefab);
                entityManager.AddComponent<Dead>(onBoard);
                entityManager.SetComponentEnabled<Dead>(onBoard, false);
            }

            CreateEnemy(new float2(0f, 0f), health: 0);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(3));
        }

        [Test]
        public void Update_BoardFull_APowerDropIsRefused_WithoutStartingItsCooldown()
        {
            for (var i = 0; i < 3; i++)
            {
                var onBoard = entityManager.Instantiate(healthPrefab);
                entityManager.AddComponent<Dead>(onBoard);
                entityManager.SetComponentEnabled<Dead>(onBoard, false);
            }

            CreateEnemy(new float2(0f, 0f), health: 0, healthChance: 0f, powerChance: 1f);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(3));
            using var state = entityManager.CreateEntityQuery(typeof(GameState));
            Assert.That(state.GetSingleton<GameState>().NextPowerDropAt, Is.Zero, "the next power drop isn't held back by one that never came");
        }

        [Test]
        public void Update_TwoOnTheBoardAndTwoKills_OnlyOneMoreDrops()
        {
            for (var i = 0; i < 2; i++)
            {
                var onBoard = entityManager.Instantiate(healthPrefab);
                entityManager.AddComponent<Dead>(onBoard);
                entityManager.SetComponentEnabled<Dead>(onBoard, false);
            }

            CreateEnemy(new float2(0f, 0f), health: 0);
            CreateEnemy(new float2(3f, 0f), health: 0);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(3), "the cap counts drops made in the same step");
        }

        [Test]
        public void Update_NoCapSet_PickupsStillDrop()
        {
            using (var rules = entityManager.CreateEntityQuery(typeof(WinRules)))
            {
                rules.SetSingleton(new WinRules { PowerDropCooldown = 20f });
            }

            for (var i = 0; i < 3; i++)
            {
                var onBoard = entityManager.Instantiate(healthPrefab);
                entityManager.AddComponent<Dead>(onBoard);
                entityManager.SetComponentEnabled<Dead>(onBoard, false);
            }

            CreateEnemy(new float2(0f, 0f), health: 0);

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(4), "0 means uncapped, like a 0 cooldown");
        }

        [Test]
        public void Update_LastLifeNearlyEmpty_HealthPityMakesADropCertain()
        {
            using (var rules = entityManager.CreateEntityQuery(typeof(WinRules)))
            {
                rules.SetSingleton(new WinRules { PowerDropCooldown = 20f, HealthPity = 0.3f });
            }

            using (var state = entityManager.CreateEntityQuery(typeof(GameState)))
            {
                state.SetSingleton(new GameState { Lives = 1, MaxLives = 3 });
            }

            var player = entityManager.CreateEntity(typeof(LunarDeploy.Player.PlayerTag), typeof(Health));
            entityManager.SetComponentData(player, new Health { Value = 0, Max = 3 });

            // 0.77 alone misses often across 20 kills; boosted by 30% it is certain.
            for (var i = 0; i < 20; i++)
            {
                CreateEnemy(new float2(i, 0f), health: 0, healthChance: 0.77f);
            }

            Step();

            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(20));
        }

        [Test]
        public void Update_AtMaxPowerAWhile_SomeButNotAllPowerDropsAreHearts()
        {
            using (var rules = entityManager.CreateEntityQuery(typeof(WinRules)))
            {
                rules.SetSingleton(new WinRules { FullPity = 0.5f, FullPitySeconds = 60f });
            }

            using (var state = entityManager.CreateEntityQuery(typeof(GameState)))
            {
                state.SetSingleton(new GameState { FullPowerSeconds = 120f });
            }

            for (var i = 0; i < 40; i++)
            {
                CreateEnemy(new float2(i, 0f), health: 0, healthChance: 0f, powerChance: 1f);
            }

            Step();

            // Half of each power chance goes to hearts: about 20 of 40, and never all of one.
            using var query = entityManager.CreateEntityQuery(typeof(Pickup), typeof(LocalTransform));
            var hearts = 0;
            foreach (var pickup in query.ToComponentDataArray<Pickup>(Unity.Collections.Allocator.Temp))
            {
                hearts += pickup.Kind == PickupKind.Health ? 1 : 0;
            }

            Assert.That(query.CalculateEntityCount(), Is.EqualTo(40));
            Assert.That(hearts, Is.InRange(8, 32));
        }

        private Entity CreatePrefab(PickupKind kind)
        {
            var prefab = entityManager.CreateEntity(typeof(Prefab), typeof(Pickup), typeof(LocalTransform));
            entityManager.SetComponentData(prefab, new Pickup { Kind = kind });
            entityManager.SetComponentData(prefab, LocalTransform.FromScale(0.7f));
            return prefab;
        }

        private void CreateEnemy(float2 position, int health, float healthChance = 1f, float powerChance = 0f)
        {
            var enemy = entityManager.CreateEntity(typeof(EnemyTag), typeof(Dead), typeof(Health), typeof(LocalTransform), typeof(Drop));
            entityManager.SetComponentData(enemy, new Health { Value = health, Max = 3 });
            entityManager.SetComponentData(enemy, LocalTransform.FromPosition(new float3(position, 0f)));
            entityManager.SetComponentData(enemy, new Drop { HealthPrefab = healthPrefab, HealthChance = healthChance, PowerPrefab = powerPrefab, PowerChance = powerChance });
        }

        private void Step()
        {
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
            world.GetExistingSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>().Update();
        }
    }
}
