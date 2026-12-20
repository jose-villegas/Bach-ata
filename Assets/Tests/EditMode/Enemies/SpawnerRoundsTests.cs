using BachAta.Enemies;
using NUnit.Framework;

namespace BachAta.Tests.Enemies
{
    internal class SpawnerRoundsTests
    {
        private const float Interval = 1f;

        [Test]
        public void Step_TimerNotElapsed_DoesNotSpawn()
        {
            var spawner = NewSpawner(enemiesPerRound: 3);

            Assert.That(SpawnerRounds.Step(ref spawner, 0.5f, 0, 1f, out _), Is.EqualTo(0));
        }

        [Test]
        public void Step_SpawningFullRound_SpawnsExactlyEnemiesPerRoundThenClears()
        {
            var spawner = NewSpawner(enemiesPerRound: 3);

            var spawned = 0;
            for (var i = 0; i < 10; i++)
            {
                spawned += SpawnerRounds.Step(ref spawner, Interval, aliveEnemies: 1, 1f, out _);
            }

            Assert.That(spawned, Is.EqualTo(3));
            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Clearing));
        }

        [Test]
        public void Step_ClearingWithEnemiesAlive_WaitsWithoutClearing()
        {
            var spawner = NewSpawner(enemiesPerRound: 1);
            spawner.Phase = SpawnerPhase.Clearing;

            SpawnerRounds.Step(ref spawner, Interval, aliveEnemies: 2, 1f, out var cleared);

            Assert.That(cleared, Is.False);
            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Clearing));
        }

        [Test]
        public void Step_ClearingWithNoEnemies_ReportsClearedOnceAndStartsBreak()
        {
            var spawner = NewSpawner(enemiesPerRound: 1);
            spawner.Phase = SpawnerPhase.Clearing;

            SpawnerRounds.Step(ref spawner, 0.1f, aliveEnemies: 0, 1f, out var cleared);
            SpawnerRounds.Step(ref spawner, 0.1f, aliveEnemies: 0, 1f, out var clearedAgain);

            Assert.That(cleared, Is.True);
            Assert.That(clearedAgain, Is.False);
            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Break));
        }

        [Test]
        public void Step_BreakElapsed_StartsFasterRound()
        {
            var spawner = NewSpawner(enemiesPerRound: 2);
            spawner.Phase = SpawnerPhase.Break;
            spawner.Timer = 0.5f;
            spawner.SpawnedThisRound = 2;

            SpawnerRounds.Step(ref spawner, 1f, 0, 1f, out _);

            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Spawning));
            Assert.That(spawner.SpawnedThisRound, Is.EqualTo(0));
            Assert.That(spawner.Interval, Is.EqualTo(Interval * 0.5f).Within(1e-5f));
        }

        [Test]
        public void Step_BreakElapsed_NextRoundHasMoreEnemiesUpToTheCap()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            spawner.EnemiesPerRoundGrowth = 2;
            spawner.MaxEnemiesPerRound = 11;

            StartNextRound(ref spawner);
            Assert.That(spawner.EnemiesPerRound, Is.EqualTo(10));

            StartNextRound(ref spawner);
            Assert.That(spawner.EnemiesPerRound, Is.EqualTo(11), "capped");
        }

        [Test]
        public void Step_ManyRounds_IntervalStopsAtItsFloor()
        {
            var spawner = NewSpawner(enemiesPerRound: 1);
            spawner.MinInterval = 0.3f;

            for (var i = 0; i < 20; i++)
            {
                StartNextRound(ref spawner);
            }

            Assert.That(spawner.Interval, Is.EqualTo(0.3f).Within(1e-5f));
        }

        private static void StartNextRound(ref EnemySpawner spawner)
        {
            spawner.Phase = SpawnerPhase.Break;
            spawner.Timer = 0f;
            SpawnerRounds.Step(ref spawner, 0.1f, 0, 1f, out _);
        }

        private static EnemySpawner NewSpawner(int enemiesPerRound)
        {
            return new EnemySpawner
            {
                Interval = Interval,
                Timer = Interval,
                EnemiesPerRound = enemiesPerRound,
                MaxEnemiesPerRound = enemiesPerRound,
                RoundBreak = 2f,
                IntervalScalePerRound = 0.5f,
                Phase = SpawnerPhase.Spawning,
                Multiplier = 1f,
                RoundTarget = enemiesPerRound,
                MaxMultiplier = 3f,
                Random = Unity.Mathematics.Random.CreateFromIndex(7),
            };
        }

        [Test]
        public void GiveBack_WhileSpawning_OnlyLowersTheCount()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            spawner.SpawnedThisRound = 5;

            SpawnerRounds.GiveBack(ref spawner, 2);

            Assert.That(spawner.SpawnedThisRound, Is.EqualTo(3));
            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Spawning));
        }

        [Test]
        public void GiveBack_BelowZero_ClampsAtZero()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            spawner.SpawnedThisRound = 1;

            SpawnerRounds.GiveBack(ref spawner, 3);

            Assert.That(spawner.SpawnedThisRound, Is.EqualTo(0));
        }

        [Test]
        public void GiveBack_DuringABreak_LeavesTheBreak()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            spawner.Phase = SpawnerPhase.Break;
            spawner.SpawnedThisRound = 8;

            SpawnerRounds.GiveBack(ref spawner, 1);

            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Break), "only a round still being cleared reopens");
        }

        [TestCase(0, 1f)]
        [TestCase(2, 2f)]
        [TestCase(4, 3f)]
        public void MultiplierCap_StartingGunIsOne_MaxPowerIsTheMax(int level, float expected)
        {
            Assert.That(SpawnerRounds.MultiplierCap(level, topLevel: 4, maxMultiplier: 3f), Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void BeginRound_CapOne_TakesNoRoll_AndKeepsTheBaseCount()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            var before = spawner.Random.state;

            SpawnerRounds.BeginRound(ref spawner, 1f);

            Assert.That(spawner.Multiplier, Is.EqualTo(1f));
            Assert.That(spawner.RoundTarget, Is.EqualTo(8));
            Assert.That(spawner.Random.state, Is.EqualTo(before), "a seed replays as it did before power scaling");
        }

        [Test]
        public void BeginRound_ManyRolls_StayBetweenOneAndTheCap()
        {
            var spawner = NewSpawner(enemiesPerRound: 10);
            for (var i = 0; i < 200; i++)
            {
                SpawnerRounds.BeginRound(ref spawner, 2.5f);

                Assert.That(spawner.Multiplier, Is.InRange(1f, 2.5f));
                Assert.That(spawner.RoundTarget, Is.EqualTo((int)System.Math.Round(10 * spawner.Multiplier, System.MidpointRounding.AwayFromZero)).Within(1));
            }
        }

        [Test]
        public void Step_AFractionalMultiplier_SpreadsToTheDecimal_InTheSameTicks()
        {
            var spawner = NewSpawner(enemiesPerRound: 4);
            spawner.Multiplier = 2.5f;
            spawner.RoundTarget = 10;

            var perTick = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 4; i++)
            {
                perTick.Add(SpawnerRounds.Step(ref spawner, Interval, aliveEnemies: 1, 3f, out _));
            }

            Assert.That(perTick, Is.EqualTo(new[] { 2, 3, 2, 3 }), "2.5x alternates, never rounds every tick up");
            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Clearing), "the same four ticks as a 1x round");
        }

        [Test]
        public void Step_BreakElapsed_RollsTheNextRoundAgainstTheCap()
        {
            var spawner = NewSpawner(enemiesPerRound: 10);
            spawner.Phase = SpawnerPhase.Break;
            spawner.Timer = 0.1f;

            SpawnerRounds.Step(ref spawner, 0.2f, 0, 3f, out _);

            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Spawning));
            Assert.That(spawner.Multiplier, Is.InRange(1f, 3f));
            Assert.That(spawner.RoundTarget, Is.GreaterThanOrEqualTo(10));
        }

        [Test]
        public void GiveBack_ScaledRound_ReopensAgainstTheRoundsOwnCount()
        {
            var spawner = NewSpawner(enemiesPerRound: 8);
            spawner.RoundTarget = 20;
            spawner.SpawnedThisRound = 20;
            spawner.Phase = SpawnerPhase.Clearing;

            SpawnerRounds.GiveBack(ref spawner, 3);

            Assert.That(spawner.Phase, Is.EqualTo(SpawnerPhase.Spawning), "17 of 20: the round still has enemies to send");
        }
    }
}
