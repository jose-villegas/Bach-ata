using BachAta.Rules;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Entities;

namespace BachAta.Tests.Rules
{
    internal class WinConditionsTests
    {
        private World world;
        private DynamicBuffer<WinConditionElement> conditions;

        [SetUp]
        public void SetUp()
        {
            world = new World("WinConditionsTest");
            var entity = world.EntityManager.CreateEntity(typeof(WinConditionElement));
            conditions = world.EntityManager.GetBuffer<WinConditionElement>(entity);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [TestCase(WinConditionKind.SurviveSeconds, 12.5f)]
        [TestCase(WinConditionKind.ReachScore, 900f)]
        [TestCase(WinConditionKind.DestroyEnemies, 7f)]
        [TestCase(WinConditionKind.ClearRounds, 2f)]
        public void Progress_EachKind_ReadsItsStat(WinConditionKind kind, float expected)
        {
            var state = new GameState { ElapsedSeconds = 12.5f, Score = 900, Kills = 7, RoundsCleared = 2 };

            Assert.That(WinConditions.Progress(kind, state), Is.EqualTo(expected));
        }

        [Test]
        public void IsMet_AfterWins_TargetGrowsByGrowthPerWin()
        {
            var condition = new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 5, GrowthPerWin = 5 };

            Assert.That(WinConditions.TargetFor(condition, wins: 2), Is.EqualTo(15f));
            Assert.That(WinConditions.IsMet(condition, new GameState { RoundsCleared = 5, Wins = 1 }), Is.False);
            Assert.That(WinConditions.IsMet(condition, new GameState { RoundsCleared = 10, Wins = 1 }), Is.True);
        }

        [TestCase(100, 0, 0.25f, 100)]
        [TestCase(100, 4, 0.25f, 200)]
        [TestCase(250, 2, 0.25f, 400, TestName = "KillScore_375_RoundsHalfUpTo400")]
        [TestCase(100, 3, 0.05f, 100, TestName = "KillScore_115_RoundsDownTo100")]
        [TestCase(100, 5, 0.25f, 250, TestName = "KillScore_225_RoundsUpTo250")]
        [TestCase(250, 1, 0.25f, 300, TestName = "KillScore_312_RoundsTo300")]
        public void KillScore_GrowsWithRoundsAndLandsOnMultiplesOf50(int baseScore, int rounds, float bonus, int expected)
        {
            Assert.That(WinConditions.KillScore(baseScore, rounds, bonus, step: 50), Is.EqualTo(expected));
        }

        [Test]
        public void IsMet_ProgressEqualsTarget_IsMet()
        {
            var condition = new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 3 };

            Assert.That(WinConditions.IsMet(condition, new GameState { RoundsCleared = 3 }), Is.True);
            Assert.That(WinConditions.IsMet(condition, new GameState { RoundsCleared = 2 }), Is.False);
        }

        [Test]
        public void AreMet_AnyWithOneMet_True()
        {
            AddRoundsAndScore();

            Assert.That(WinConditions.AreMet(WinMode.Any, conditions, new GameState { RoundsCleared = 5, Score = 10 }), Is.True);
        }

        [Test]
        public void AreMet_AllWithOneMet_False()
        {
            AddRoundsAndScore();

            Assert.That(WinConditions.AreMet(WinMode.All, conditions, new GameState { RoundsCleared = 5, Score = 10 }), Is.False);
        }

        [Test]
        public void AreMet_AllWithEveryConditionMet_True()
        {
            AddRoundsAndScore();

            Assert.That(WinConditions.AreMet(WinMode.All, conditions, new GameState { RoundsCleared = 5, Score = 1000 }), Is.True);
        }

        // An empty list is an endless level, never an instant win, in either mode.
        [TestCase(WinMode.Any)]
        [TestCase(WinMode.All)]
        public void AreMet_NoConditions_False(WinMode mode)
        {
            Assert.That(WinConditions.AreMet(mode, conditions, new GameState { Score = 999999 }), Is.False);
        }

        private void AddRoundsAndScore()
        {
            conditions.Add(new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 5 });
            conditions.Add(new WinConditionElement { Kind = WinConditionKind.ReachScore, Target = 1000 });
        }

        [Test]
        public void Progress_CountsFromTheLevelStart()
        {
            var state = new GameState { Score = 9000, LevelStartScore = 6000, Kills = 30, LevelStartKills = 25 };

            Assert.That(WinConditions.Progress(WinConditionKind.ReachScore, state), Is.EqualTo(3000f));
            Assert.That(WinConditions.Progress(WinConditionKind.DestroyEnemies, state), Is.EqualTo(5f));
        }
    }
}
