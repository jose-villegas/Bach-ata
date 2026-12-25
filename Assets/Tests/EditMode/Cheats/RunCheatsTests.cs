using System;
using BachAta.Bosses;
using BachAta.Cheats;
using BachAta.Combat;
using BachAta.Enemies;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Entities;

namespace BachAta.Tests.Cheats
{
    internal class RunCheatsTests
    {
        private const int BossEvery = 4;

        private World world;
        private EntityManager manager;
        private RunCheats cheats;
        private Entity rules;
        private Entity ship;
        private Entity spawner;

        [SetUp]
        public void SetUp()
        {
            world = new World("RunCheatsTests");
            manager = world.EntityManager;
            rules = manager.CreateEntity(typeof(GameState), typeof(BossStages));
            manager.SetComponentData(rules, new GameState { Lives = 2, MaxLives = 3, Score = 500, RoundsCleared = 2, LevelStartRounds = 1, LevelStartScore = 100 });
            manager.SetComponentData(rules, new BossStages { EveryRounds = BossEvery });

            ship = manager.CreateEntity(typeof(PlayerTag), typeof(Invulnerability), typeof(WeaponLevel), typeof(Shield));
            manager.SetComponentData(ship, new Invulnerability { BlinkInterval = 0.1f });
            manager.SetComponentData(ship, new Shield { Levels = 3, PerLevel = 12 });
            var guns = manager.AddBuffer<WeaponLevelStats>(ship);
            guns.Add(default);
            guns.Add(default);
            guns.Add(default);

            spawner = manager.CreateEntity(typeof(EnemySpawner), typeof(InitialEnemySpawner));
            var initial = new EnemySpawner { Interval = 1f, IntervalScalePerRound = 0.5f, MinInterval = 0.1f, EnemiesPerRound = 5, EnemiesPerRoundGrowth = 2, MaxEnemiesPerRound = 50 };
            manager.SetComponentData(spawner, new InitialEnemySpawner { Value = initial });
            manager.SetComponentData(spawner, initial);
            cheats = new RunCheats(world);
        }

        [TearDown]
        public void TearDown()
        {
            cheats.Dispose();
            world.Dispose();
        }

        private static readonly TestCaseData[] EveryCheat =
        {
            Cheat("lives", run => run.Lives = 1),
            Cheat("gun", run => run.Gun = 3),
            Cheat("shield", run => run.Shield = 2),
            Cheat("score", run => run.Score = 9000),
            Cheat("round", run => run.GoToRound(7)),
            Cheat("boss", run => run.GoToBoss()),
            Cheat("clear", run => run.ClearField()),
            Cheat("win", run => run.Finish(true)),
            Cheat("lose", run => run.Finish(false)),
            Cheat("no damage", run =>
            {
                run.Safe = true;
                run.Tick(false);
            }),
            Cheat("speed or bot", run => run.Tick(true)),
        };

        [TestCaseSource(nameof(EveryCheat))]
        public void EveryCheat_TakesTheRunOffTheBoards(Action<RunCheats> cheat)
        {
            Assert.That(Game().Ranked, Is.True);

            cheat(cheats);

            Assert.That(Game().Ranked, Is.False);
        }

        [Test]
        public void Tick_NothingOn_RunStillCounts()
        {
            cheats.Tick(false);

            Assert.That(Game().Ranked, Is.True);
        }

        [Test]
        public void Tick_SafeInANewRun_MarksThatOneToo()
        {
            cheats.Safe = true;
            cheats.Tick(false);
            manager.SetComponentData(rules, new GameState { Lives = 3, MaxLives = 3 });

            cheats.Tick(false);

            Assert.That(Game().Ranked, Is.False);
            Assert.That(manager.GetComponentData<Invulnerability>(ship).Remaining, Is.GreaterThan(0.5f));
        }

        // 1 step a frame is normal play at 60 fps; 8 is four times the speed at 30 fps; 80 is a hitch on top.
        [TestCase(1)]
        [TestCase(8)]
        [TestCase(80)]
        public void Safe_ManyStepsAFrame_KeepsTheShipUnhurtAndInSight(int steps)
        {
            cheats.Safe = true;
            for (var frame = 0; frame < 30; frame++)
            {
                cheats.Tick(false);
                var protection = manager.GetComponentData<Invulnerability>(ship);
                protection.Remaining -= steps / 60f;
                manager.SetComponentData(ship, protection);

                Assert.That(protection.Remaining, Is.Positive);
                Assert.That(PlayerBlinkSystem.IsHidden(protection.Remaining, protection.BlinkInterval), Is.False);
            }
        }

        [Test]
        public void Safe_OnAndOffTwice_KeepsTheShieldThenLetsItGo()
        {
            cheats.Shield = 1;
            for (var time = 0; time < 2; time++)
            {
                cheats.Safe = true;
                cheats.Tick(false);
                var kept = manager.GetComponentData<Shield>(ship);
                Assert.That(ShieldMath.Spend(ref kept, 40), Is.EqualTo(12), "it still hits back with what it holds");
                Assert.That(kept.Points, Is.EqualTo(12));
                Assert.That(kept.Level, Is.EqualTo(1));

                cheats.Safe = false;
                Assert.That(manager.GetComponentData<Invulnerability>(ship).BlinkInterval, Is.EqualTo(0.1f));
                Assert.That(manager.GetComponentData<Invulnerability>(ship).Remaining, Is.Zero);
                var shield = manager.GetComponentData<Shield>(ship);
                ShieldMath.Spend(ref shield, 5);
                Assert.That(shield.Points, Is.EqualTo(7));
            }
        }

        [Test]
        public void Setters_OutOfRange_StayInTheGamesLimits()
        {
            cheats.Lives = 99;
            cheats.Gun = 99;
            cheats.Shield = 99;

            Assert.That(Game().Lives, Is.EqualTo(3));
            Assert.That(manager.GetComponentData<WeaponLevel>(ship).Level, Is.EqualTo(2));
            Assert.That(manager.GetComponentData<Shield>(ship).Points, Is.EqualTo(36));

            cheats.Lives = 0;
            Assert.That(Game().Lives, Is.EqualTo(1), "only Lose ends a run");
        }

        [Test]
        public void Score_Set_LeavesTheObjectiveWhereItWas()
        {
            cheats.Score = 90_000;

            Assert.That(Game().Score, Is.EqualTo(90_000));
            Assert.That(Game().Score - Game().LevelStartScore, Is.EqualTo(400));
        }

        // Worked out by hand: 5 enemies a second apart, 2 more and twice as fast each round, but not in boss rounds 4 and 8.
        [TestCase(2, 7, 0.5f)]
        [TestCase(3, 9, 0.25f)]
        [TestCase(5, 11, 0.125f)]
        [TestCase(6, 13, 0.1f)]
        [TestCase(9, 17, 0.1f)]
        public void GoToRound_Later_GrowsTheSpawnerAsPlayingThereWould(int round, int enemies, float interval)
        {
            cheats.GoToRound(round);
            var jumped = manager.GetComponentData<EnemySpawner>(spawner);
            Assert.That(jumped.Phase, Is.EqualTo(SpawnerPhase.Break));
            SpawnerRounds.Step(ref jumped, jumped.Timer, 0, 1f, out _);

            Assert.That(cheats.Round, Is.EqualTo(round));
            Assert.That(jumped.Phase, Is.EqualTo(SpawnerPhase.Spawning));
            Assert.That(jumped.EnemiesPerRound, Is.EqualTo(enemies));
            Assert.That(jumped.Interval, Is.EqualTo(interval).Within(1e-5f));
            Assert.That(Game().RoundsCleared - Game().LevelStartRounds, Is.EqualTo(1), "skipped rounds don't win the level");
        }

        [Test]
        public void GoToRound_LeavesNoBossBehind()
        {
            var game = Game();
            game.Practice = BossGoal.Core;
            game.Stage = new BossStage { Number = 1 };
            game.BossRemaining = 40;
            manager.SetComponentData(rules, game);
            manager.CreateEntity(typeof(BossBody));
            manager.CreateEntity(typeof(EnemyTag));

            cheats.GoToRound(1);

            Assert.That(Count<BossBody>() + Count<EnemyTag>(), Is.EqualTo(0));
            Assert.That(Game().Stage.Active, Is.False);
            Assert.That(Game().BossRemaining, Is.EqualTo(0));
            Assert.That(Game().Practice, Is.EqualTo(BossGoal.None));
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void ClearField_InBossPractice_WinsItAndLeavesNoHalfBoss(BossGoal goal)
        {
            var game = Game();
            game.Practice = goal;
            game.BossRemaining = 40;
            manager.SetComponentData(rules, game);
            var body = manager.CreateEntity(typeof(BossBody));
            var part = manager.CreateEntity(typeof(BossPart), typeof(EnemyTag));
            manager.AddBuffer<BossJoint>(body).Add(new BossJoint { Part = part });

            cheats.ClearField();

            Assert.That(Count<BossPart>(), Is.EqualTo(0));
            Assert.That(Count<BossBody>(), Is.EqualTo(0), "a body without its parts reads entities that are gone");
            Assert.That(Game().Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(Game().Practice, Is.EqualTo(goal));
        }

        [Test]
        public void GoToBoss_StopsAtTheRoundThatHasOne()
        {
            cheats.GoToBoss();
            Assert.That(cheats.Round, Is.EqualTo(BossEvery));

            var game = Game();
            game.Stage = new BossStage { Number = 1 };
            manager.SetComponentData(rules, game);
            cheats.GoToBoss();
            Assert.That(cheats.Round, Is.EqualTo(BossEvery * 2), "past the one being fought");
        }

        [TestCase(true, GamePhase.Victory)]
        [TestCase(false, GamePhase.GameOver)]
        public void Finish_EndsTheRound(bool win, GamePhase phase)
        {
            cheats.Finish(win);

            Assert.That(Game().Phase, Is.EqualTo(phase));
        }

        [Test]
        public void NotPlaying_NothingChanges()
        {
            manager.SetComponentData(rules, new GameState { Phase = GamePhase.GameOver, Score = 70 });

            cheats.Score = 9000;
            cheats.Finish(true);
            cheats.GoToRound(5);

            Assert.That(Game().Phase, Is.EqualTo(GamePhase.GameOver));
            Assert.That(Game().Score, Is.EqualTo(70));
        }

        private static TestCaseData Cheat(string name, Action<RunCheats> cheat)
        {
            return new TestCaseData(cheat).SetName("EveryCheat_TakesTheRunOffTheBoards(" + name + ")");
        }

        private GameState Game()
        {
            return manager.GetComponentData<GameState>(rules);
        }

        private int Count<T>()
        {
            using var query = manager.CreateEntityQuery(typeof(T));
            return query.CalculateEntityCountWithoutFiltering();
        }
    }
}
