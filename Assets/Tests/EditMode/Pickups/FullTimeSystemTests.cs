using LunarDeploy.Combat;
using LunarDeploy.Pickups;
using LunarDeploy.Player;
using LunarDeploy.Simulation;
using LunarDeploy.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace LunarDeploy.Tests.Pickups
{
    public class FullTimeSystemTests
    {
        private const float Step = 1f / 60f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity player;

        [SetUp]
        public void SetUp()
        {
            world = new World("FullTimeSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<FullTimeSystem>();
            entityManager.CreateSingleton(new GameState { Phase = GamePhase.Playing, Lives = 3, MaxLives = 3 });
            player = entityManager.CreateEntity(typeof(PlayerTag));
            entityManager.AddComponentData(player, new Health { Value = 10, Max = 10 });
            entityManager.AddComponentData(player, new WeaponLevel { Level = 2 });
            var stats = entityManager.AddBuffer<WeaponLevelStats>(player);
            stats.Add(default);
            stats.Add(default);
            stats.Add(default);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_HeldFull_CountsTheSeconds_AndStartsOverOnceNot()
        {
            Tick(60);
            var state = State();
            Assert.That(state.FullPowerSeconds, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(state.FullHealthSeconds, Is.EqualTo(1f).Within(1e-3f));

            entityManager.SetComponentData(player, new WeaponLevel { Level = 1 });
            entityManager.SetComponentData(player, new Health { Value = 9, Max = 10 });
            Tick(1);
            state = State();
            Assert.That(state.FullPowerSeconds, Is.Zero);
            Assert.That(state.FullHealthSeconds, Is.Zero);
        }

        [Test]
        public void Update_FullHealthButALifeLost_IsNotFull()
        {
            using (var query = entityManager.CreateEntityQuery(typeof(GameState)))
            {
                query.SetSingleton(new GameState { Phase = GamePhase.Playing, Lives = 2, MaxLives = 3 });
            }

            Tick(10);
            Assert.That(State().FullHealthSeconds, Is.Zero, "a heart would still bring a life back");
        }

        private GameState State()
        {
            using var query = entityManager.CreateEntityQuery(typeof(GameState));
            return query.GetSingleton<GameState>();
        }

        private void Tick(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                world.SetTime(new TimeData(i * Step, Step));
                system.Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }
    }
}
