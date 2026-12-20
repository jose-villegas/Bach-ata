using BachAta.Rules;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace BachAta.Tests.Rules
{
    internal class GameRulesSystemTests
    {
        private const float DeltaTime = 0.5f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity rules;

        [SetUp]
        public void SetUp()
        {
            world = new World("GameRulesSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<GameRulesSystem>();

            rules = entityManager.CreateEntity(typeof(GameState), typeof(WinRules), typeof(WinConditionElement));
            entityManager.SetComponentData(rules, new GameState { Lives = 3 });
            entityManager.SetComponentData(rules, new WinRules { Mode = WinMode.Any });
            entityManager.GetBuffer<WinConditionElement>(rules)
                .Add(new WinConditionElement { Kind = WinConditionKind.SurviveSeconds, Target = 1f });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_Playing_AccumulatesElapsedSeconds()
        {
            Step();

            Assert.That(State().ElapsedSeconds, Is.EqualTo(DeltaTime).Within(1e-5f));
            Assert.That(State().Phase, Is.EqualTo(GamePhase.Playing));
        }

        [Test]
        public void Update_StressActive_ConditionReachedButStillPlaying()
        {
            entityManager.CreateSingleton(new Stress { Level = 1 });

            Step();
            Step();

            Assert.That(State().ElapsedSeconds, Is.EqualTo(2f * DeltaTime).Within(1e-5f));
            Assert.That(State().Phase, Is.EqualTo(GamePhase.Playing));
        }

        [Test]
        public void Update_ConditionReached_SetsVictory()
        {
            Step();
            Step();

            Assert.That(State().Phase, Is.EqualTo(GamePhase.Victory));
        }

        // Losing the last life in the same step the condition would be met is still a loss.
        [Test]
        public void Update_AlreadyGameOver_NeverBecomesVictory()
        {
            entityManager.SetComponentData(rules, new GameState { Phase = GamePhase.GameOver, ElapsedSeconds = 5f });

            Step();

            Assert.That(State().Phase, Is.EqualTo(GamePhase.GameOver));
            Assert.That(State().ElapsedSeconds, Is.EqualTo(5f));
        }

        private void Step()
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + DeltaTime, DeltaTime));
            system.Update(world.Unmanaged);
            entityManager.CompleteAllTrackedJobs();
        }

        private GameState State()
        {
            return entityManager.GetComponentData<GameState>(rules);
        }
    }
}
