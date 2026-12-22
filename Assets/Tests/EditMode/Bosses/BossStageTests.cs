using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Presentation.Audio;
using BachAta.Presentation.Hud;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Tests.Localization;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [Test]
        public void ThirtyRoundsGiveSixBossesWithoutChangingTheLevelOrRollingAnExtraWave()
        {
            var spawner = StageRun(0);
            for (var round = 1; round <= 30; round++)
            {
                var previous = manager.GetComponentData<EnemySpawner>(spawner);
                if (round % 5 == 0)
                {
                    Assert.That(ReadRun().BossIncoming, Is.True);
                    EnterStage();
                    var state = ReadRun();
                    Assert.That(state.Stage.Number, Is.EqualTo(round / 5));
                    Assert.That(state.Stage.Major, Is.EqualTo(round % 15 == 0));
                    Assert.That(state.Practice, Is.EqualTo(BossGoal.None));
                    Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(18 + round / 5));
                    if (round % 10 == 5)
                    {
                        Assert.That(state.Objective, Is.EqualTo(BossGoal.Core));
                        SetPhase(.85f);
                        Shoot(Part(BossRole.Core), 1000);
                    }
                    else
                    {
                        Assert.That(state.Objective, Is.EqualTo(BossGoal.Dismantle));
                        using var targets = parts.ToEntityArray(Allocator.Temp);
                        foreach (var target in targets)
                        {
                            Shoot(target, 1000);
                        }
                    }

                    Tick<GameRulesSystem>();
                    Assert.That(manager.GetComponentData<EnemySpawner>(spawner), Is.EqualTo(previous));
                    Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
                }
                else
                {
                    Assert.That(ReadRun().Stage.Active, Is.False);
                    if (previous.Phase == SpawnerPhase.Break)
                    {
                        StepRound();
                        StepRound();
                        Assert.That(manager.GetComponentData<EnemySpawner>(spawner).Phase, Is.EqualTo(SpawnerPhase.Spawning));
                    }

                    var wave = manager.GetComponentData<EnemySpawner>(spawner);
                    wave.Phase = SpawnerPhase.Clearing;
                    manager.SetComponentData(spawner, wave);
                    StepRound();
                }

                Assert.That(ReadRun().RoundsCleared, Is.EqualTo(round));
                Assert.That(ReadRun().IsPlaying, Is.True);
                Assert.That(ReadRun().Wins, Is.EqualTo(91));
            }
        }

        [Test]
        public void SeedChangesTheCreatureWithoutChangingTheEncounterSchedule()
        {
            var stages = EnemySpawnerAuthoring.DefaultStages;
            var seed = new RunSeed(1234);
            var other = new RunSeed(5678);
            for (var cleared = 0; cleared < 60; cleared++)
            {
                var authored = stages.Next(cleared);
                var stage = stages.Next(cleared, seed);
                Assert.That(stage.Active, Is.EqualTo(authored.Active));
                if (!stage.Active)
                {
                    continue;
                }

                Assert.That(stage.SeedOffset, Is.Not.EqualTo(stages.Next(cleared, other).SeedOffset));
                Assert.That(stage.Major, Is.EqualTo(authored.Major));
                Assert.That(stage.Goal, Is.EqualTo(authored.Goal));
                Assert.That(stage.HealthScale, Is.EqualTo(authored.HealthScale));
            }

            StageRun(3);
            var state = ReadRun();
            state.Seed = seed;
            manager.SetComponentData(game, state);
            StepRound();
            EnterStage(false);
            var first = bodies.GetSingleton<BossBody>().Seed;
            Assert.That(first, Is.EqualTo(EnemySpawnerAuthoring.DefaultBoss.FirstSeed + stages.Next(4, seed).SeedOffset));
            Assert.That(first, Is.Not.EqualTo(EnemySpawnerAuthoring.DefaultBoss.FirstSeed));
            Assert.That(stages.Next(9, seed).SeedOffset, Is.Not.EqualTo(stages.Next(4, seed).SeedOffset));
        }

        [Test]
        public void WarningLetsExistingThreatsAndAlreadyQueuedShotsFinish()
        {
            StageRun(3);
            var scout = manager.CreateEntity(typeof(EnemyTag));
            StepRound();
            Assert.That(ReadRun().Stage.Active, Is.False);
            manager.DestroyEntity(scout);
            var hole = manager.CreateEntity(typeof(WormHole));
            var worm = manager.CreateEntity(typeof(EnemyTag), typeof(WormLink), typeof(HealthOwner));
            var fold = manager.CreateEntity(typeof(EnemyTag), typeof(LoomFold));
            var bullet = manager.CreateEntity(typeof(EnemyBulletTag));
            var queued = commands.CreateCommandBuffer();
            queued.AddComponent<EnemyBulletTag>(queued.CreateEntity());
            queued.AddComponent<LoomFold>(queued.CreateEntity());
            StepRound();
            Assert.That(ReadRun().BossIncoming, Is.True);
            Assert.That(ReadRun().Kills + ReadRun().Score, Is.Zero);
            Assert.That(manager.Exists(hole) && manager.Exists(worm) && manager.Exists(fold) && manager.Exists(bullet), Is.True);
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            using var folds = manager.CreateEntityQuery(typeof(LoomFold));
            EnterStage();
            Assert.That(bullets.CalculateEntityCount(), Is.EqualTo(2));
            Assert.That(folds.CalculateEntityCount(), Is.EqualTo(2));
            Assert.That(ReadRun().BossRemaining, Is.EqualTo(HealthOf(Part(BossRole.Core))));
        }

        [Test]
        public void MidFightScoreTargetWaitsUntilTheCoreDiesAndContinueKeepsTheCadence()
        {
            StageRun(3);
            manager.GetBuffer<WinConditionElement>(game).Add(new WinConditionElement { Kind = WinConditionKind.ReachScore, Target = 1 });
            StepRound();
            EnterStage();
            Shoot(Part(BossRole.Projector), 1000);
            Tick<GameRulesSystem>();
            Assert.That(ReadRun().Score, Is.Positive);
            Assert.That(ReadRun().IsPlaying, Is.True);
            var queued = commands.CreateCommandBuffer();
            queued.AddComponent<EnemyBulletTag>(queued.CreateEntity());
            SetPhase(.85f);
            Shoot(Part(BossRole.Core), 1000);
            Tick<GameRulesSystem>();
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            Assert.That(bullets.IsEmptyIgnoreFilter, Is.True);
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Victory));
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Tick<BossSpawnSystem>();
            Assert.That(ReadRun().LevelStartRounds, Is.EqualTo(5));
            Assert.That(ReadRun().LevelStartScore, Is.EqualTo(ReadRun().Score));
            Assert.That(ReadRun().Wins, Is.EqualTo(92));
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            Assert.That(debris.IsEmptyIgnoreFilter, Is.True);
            Assert.That(bodies.IsEmptyIgnoreFilter && !ReadRun().Stage.Active, Is.True);
        }

        [Test]
        public void BossItselfCountsAsTheFifthRoundForVictory()
        {
            StageRun(3);
            manager.GetBuffer<WinConditionElement>(game).Add(new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 5 });
            StepRound();
            EnterStage();
            SetPhase(.85f);
            Shoot(Part(BossRole.Core), 1000);
            Tick<GameRulesSystem>();
            Assert.That(ReadRun().RoundsCleared, Is.EqualTo(5));
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Victory));
        }

        [Test]
        public void EarlierVictoryDoesNotReplaceTheNextBossWithAnOrdinaryRound()
        {
            var spawner = StageRun(3);
            var wave = manager.GetComponentData<EnemySpawner>(spawner);
            wave.RoundBreak = 0f;
            manager.SetComponentData(spawner, wave);
            manager.GetBuffer<WinConditionElement>(game).Add(new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 4 });
            StepRound();
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Victory));
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            StepRound();
            Assert.That(ReadRun().BossIncoming, Is.True);
            EnterStage();
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(19));
        }

        [Test]
        public void LosingTheFinalLifeOnTheLastHitStillEndsTheRun()
        {
            PrepareRewards();
            StageRun(3);
            StepRound();
            EnterStage();
            manager.SetComponentData(game, new WinRules { ScoreStep = 50, ScoreBonusPerRound = .25f });
            var total = TotalPartScore(4);
            var state = ReadRun();
            state.Phase = GamePhase.GameOver;
            manager.SetComponentData(game, state);
            manager.SetComponentEnabled<Dead>(Part(BossRole.Core), true);
            Tick<BossVictorySystem>();
            Tick<GameRulesSystem>();
            commands.Update();
            using var rewards = manager.CreateEntityQuery(typeof(BossReward));
            Assert.That(rewards.IsEmptyIgnoreFilter, Is.True);
            Assert.That(ReadRun().Score, Is.EqualTo(total));
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.GameOver));
            Assert.That(ReadRun().RoundsCleared, Is.EqualTo(4));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void QuitOrRestartCancelsAPendingArrival(bool quit)
        {
            StageRun(3);
            StepRound();
            for (var i = 0; i < 10; i++)
            {
                StepRound();
            }

            using var requests = manager.CreateEntityQuery(typeof(BossRequest));
            Assert.That(requests.CalculateEntityCount(), Is.EqualTo(1));
            var pause = manager.CreateEntity(typeof(GamePause));
            Tick<BossSpawnSystem>();
            Assert.That(bodies.IsEmptyIgnoreFilter, Is.True);
            Assert.That(requests.CalculateEntityCount(), Is.EqualTo(1));
            manager.DestroyEntity(pause);
            if (quit)
            {
                manager.CreateEntity(typeof(QuitRequest));
                Tick<QuitSystem>();
                Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Ready));
            }
            else
            {
                manager.CreateEntity(typeof(RestartRequest));
                Tick<RestartSystem>();
                Assert.That(ReadRun().RoundsCleared, Is.Zero);
            }

            Tick<BossSpawnSystem>();
            Assert.That(ReadRun().Stage.Active, Is.False);
            Assert.That(requests.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void StressDoesNotScheduleABoss()
        {
            StageRun(3);
            manager.CreateSingleton(new Stress { Level = 1 });
            StepRound();
            Assert.That(ReadRun().Stage.Active, Is.False);
        }

        [TestCase(13, SpecialKind.ShockRing, SpecialKind.Rotor)]
        [TestCase(28, SpecialKind.Pincers, SpecialKind.Mines)]
        public void MajorHasFourPairsMoreHealthAndOpensWithACombination(int cleared, SpecialKind first, SpecialKind next)
        {
            StageRun(cleared);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(Invulnerability));
            manager.SetComponentData(ship, new Invulnerability { OnRespawn = 1.5f });
            var wave = manager.CreateSingleton(new Shockwave());
            StepRound();
            EnterStage();
            var stage = ReadRun().Stage;
            Assert.That(stage.Major, Is.True);
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(stage.Goal == BossGoal.Core ? 9 : 8));
            Assert.That(HealthOf(Part(BossRole.Brood)), Is.GreaterThan(EnemySpawnerAuthoring.DefaultBoss.Brood.Health));
            Assert.That(manager.GetComponentData<Invulnerability>(ship).Remaining, Is.EqualTo(1.5f));
            var arrival = manager.GetComponentData<Shockwave>(wave);
            Assert.That(arrival.Active && arrival.Entrance, Is.True);
            Assert.That(ShockwaveSystem.Reached(arrival, arrival.Origin), Is.False);
            world.SetTime(new TimeData(1, 1f / 60f));
            for (var i = 0; i < 360; i++)
            {
                Tick<BossMotionSystem>();
                var attack = manager.GetComponentData<BossSpecial>(root);
                if (attack.Kind == next)
                {
                    Assert.That(attack.Clock, Is.EqualTo(-attack.Tuning.Warning));
                    return;
                }

                Assert.That(attack.Kind, Is.EqualTo(SpecialKind.None).Or.EqualTo(first));
            }

            Assert.Fail("Major never chained the opening attack.");
        }

        [Test]
        public void DesignerCanChangeOrDisableCadenceAndHealthGrowthIsCapped()
        {
            var stages = EnemySpawnerAuthoring.DefaultStages;
            stages.EveryRounds = 4;
            stages.MajorEvery = 2;
            Assert.That(stages.Next(3).Major, Is.False);
            Assert.That(stages.Next(7).Major, Is.True);
            Assert.That(stages.Next(4).Active, Is.False);
            Assert.That(stages.Next(403).HealthScale, Is.EqualTo(stages.MaxHealthScale));
            stages.MajorEvery = 0;
            Assert.That(stages.Next(7).Major, Is.False);
            stages.EveryRounds = 0;
            Assert.That(stages.Next(3).Active, Is.False);
        }

        [Test]
        public void WarningCrestsMoveDownTheGridAsTheThemesOverlapAndTheOutgoingTrackSlows()
        {
            var stages = EnemySpawnerAuthoring.DefaultStages;
            var stage = stages.Next(4);
            var field = new float2(4.5f, 8f);
            var original = new float4(0, 0, 0, 1);
            var top = new float2(0, 4);
            var bottom = -top;
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            var previous = 1f;
            for (var frame = 0; frame <= 240; frame++)
            {
                stage.Warning = frame / 240f;
                mix.Tick(new GameState { Stage = stage }, true, 1f / 60f, tuning);
                Assert.That(mix.Normal, Is.InRange(0f, previous));
                Assert.That(mix.Normal * mix.Normal + mix.Boss * mix.Boss, Is.EqualTo(1f).Within(.00001f));
                previous = mix.Normal;
                if (frame is 120 or 216)
                {
                    Assert.That(mix.Normal, Is.Positive);
                    Assert.That(mix.Boss, Is.GreaterThan(.6f));
                    Assert.That(mix.Slowdown, Is.GreaterThanOrEqualTo(.5f));
                }
            }

            mix.Tick(new GameState { Stage = stage, BossRemaining = 1 }, true, 1f / 60f, tuning);
            Assert.That(mix.Boss, Is.EqualTo(1f));
            Assert.That(mix.Normal, Is.Zero);
            stage.Warning = 1.25f / stages.Sweeps;
            var early = new GridRenderSystem.WarningTint(stage, stages, field);
            Assert.That(early.Color(top, original).x, Is.GreaterThan(early.Color(bottom, original).x));
            stage.Warning = 1.75f / stages.Sweeps;
            var late = new GridRenderSystem.WarningTint(stage, stages, field);
            Assert.That(late.Color(bottom, original).x, Is.GreaterThan(late.Color(top, original).x));
            stage.Major = true;
            var major = new GridRenderSystem.WarningTint(stage, stages, field);
            Assert.That(major.Color(bottom, original).x, Is.GreaterThan(2 * late.Color(bottom, original).x));
            Assert.That(major.Color(top, original).w, Is.LessThan(late.Color(top, original).w));
            stage.Warning = 1f;
            Assert.That(new GridRenderSystem.WarningTint(stage, stages, field).Color(top, original), Is.EqualTo(original));
        }

        [Test]
        public void LateDecodeCrossfadesFromTheFallbackAndGameOverKeepsTheTapeStopOnTheBoss()
        {
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            var state = new GameState { Stage = EnemySpawnerAuthoring.DefaultStages.Next(14), BossRemaining = 100 };
            mix.Tick(state, false, 1f, tuning);
            Assert.That(mix.Normal, Is.EqualTo(1f));
            Assert.That(mix.Slowdown, Is.Zero);
            Assert.That(mix.Boss, Is.Zero);
            mix.Tick(state, true, .5f, tuning);
            Assert.That(mix.Normal, Is.GreaterThan(mix.Boss));
            Assert.That(mix.Boss, Is.Positive);
            mix.Tick(state, true, 1.5f, tuning);
            state.Phase = GamePhase.GameOver;
            Assert.That(mix.Tick(state, false, 1f, tuning), Is.Null);
            Assert.That(mix.Boss, Is.EqualTo(1f));
            Assert.That(mix.Normal, Is.Zero);
        }

        [Test]
        public void WinsAlternateQuietPhrasesAndSeekOnlyOnceWhileSilent()
        {
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            var fight = new GameState { Stage = EnemySpawnerAuthoring.DefaultStages.Next(4), BossRemaining = 1 };
            var rotation = new[]
            {
                (0f, 94.5f), (49.88f, 0f), (47.1f, 94.5f),
                (0f, 61.27f), (5.57f, 0f), (0f, 94.5f),
            };
            foreach (var (start, entry) in rotation)
            {
                Assert.That(mix.Tick(fight, true, 2f, tuning), Is.Null);
                var cue = mix.Tick(default, false, .01f, tuning);
                Assert.That(cue?.Start, Is.EqualTo(start));
                Assert.That(cue?.Entry, Is.EqualTo(entry));
                Assert.That(mix.Normal, Is.Zero);
                Assert.That(mix.Slowdown, Is.Zero);
                Assert.That(mix.Tick(default, false, 0f, tuning), Is.Null);
                Assert.That(mix.Tick(default, false, .5f, tuning), Is.Null);
                Assert.That(mix.Normal, Is.InRange(.01f, .05f));
                Assert.That(mix.Boss, Is.InRange(.99f, 1f));
                Assert.That(mix.Tick(default, false, 1.5f, tuning), Is.Null);
                Assert.That(mix.Normal, Is.EqualTo(.5f).Within(.0001f));
                Assert.That(mix.Boss, Is.InRange(.95f, .96f));
                Assert.That(mix.Tick(default, false, 2f, tuning), Is.Null);
                Assert.That(mix.Normal, Is.EqualTo(1f));
                Assert.That(mix.Boss, Is.InRange(.82f, .83f));
                Assert.That(mix.Tick(default, false, 3.5f, tuning), Is.Null);
                Assert.That(mix.Boss, Is.EqualTo(.5f).Within(.0001f));
                Assert.That(mix.Tick(default, false, 4.5f, tuning), Is.Null);
                Assert.That(mix.Boss, Is.EqualTo(.104f).Within(.0001f));
                Assert.That(mix.Tick(default, false, 3f, tuning), Is.Null);
                Assert.That(mix.Normal, Is.EqualTo(1f));
                Assert.That(mix.Boss, Is.Zero);
            }
        }

        [TestCase(0, 94.5f)]
        [TestCase(3, 61.27f)]
        public void OpeningHandsOffAfterTheBossFadeAndBeforeTheDrums(int index, float entry)
        {
            var tuning = MusicFlow.Tuning.Default;
            var cue = tuning.BossReturnCues[index];
            Assert.That(cue.CanSplice(175f), Is.True);
            Assert.That(cue.Start, Is.Zero);
            Assert.That(cue.Exit - cue.Overlap, Is.GreaterThan(tuning.BossFadeOutSeconds * (1f + tuning.MaxSpeedUp)));
            Assert.That(cue.Exit, Is.EqualTo(15.94f));
            Assert.That(cue.EntryStart + cue.Exit, Is.EqualTo(entry).Within(.001f));
            Assert.That(cue.Blend(15.77f), Is.Zero);
            Assert.That(cue.Blend(15.86f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(cue.Blend(15.94f), Is.EqualTo(1f));
            Assert.That(cue.Blend(16.64f), Is.EqualTo(1f));
        }

        [Test]
        public void ThirdBridgeLinesUpThePickupEighteenBarsLater()
        {
            var cues = MusicFlow.Tuning.Default.BossReturnCues;
            Assert.That(cues[1].CanSplice(175f) || cues[4].CanSplice(175f), Is.False);
            var cue = cues[2];
            Assert.That(cue.CanSplice(175f), Is.True);
            Assert.That(cue.EntryStart - cue.Start, Is.EqualTo(18 * 4 * 60f / 130f).Within(.002f));
            Assert.That(cue.EntryStart + (cue.Exit - cue.Start), Is.EqualTo(94.5f).Within(.001f));
            Assert.That(cue.Blend(61.04f), Is.Zero);
            Assert.That(cue.Blend(61.19f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(cue.Blend(61.27f), Is.EqualTo(1f));
            Assert.That(cue.CanSplice(90f), Is.False);
            cue.Overlap = 15f;
            Assert.That(cue.CanSplice(175f), Is.False);
        }

        [Test]
        public void PracticeVictoryUsesTheConfiguredCueAndFade()
        {
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            tuning.BossReturnSeconds = 6f;
            tuning.BossFadeOutSeconds = 2f;
            tuning.BossReturnCues = new[] { new MusicFlow.ReturnCue { Start = 12f } };
            var state = new GameState { Practice = BossGoal.Dismantle };
            mix.Tick(state, true, .01f, tuning);
            state.Phase = GamePhase.Victory;
            Assert.That(mix.Tick(state, false, .01f, tuning)?.Start, Is.EqualTo(12f));
            Assert.That(mix.Tick(state, false, 1f, tuning), Is.Null);
            Assert.That(mix.Boss, Is.EqualTo(.5f).Within(.0001f));
            Assert.That(mix.Tick(state, false, 2f, tuning), Is.Null);
            Assert.That(mix.Boss, Is.Zero);
            Assert.That(mix.Normal, Is.EqualTo(.5f).Within(.0001f));
        }

        [Test]
        public void GameOverKeepsTheRemainingBossMusicOnTheTapeStop()
        {
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            mix.Tick(new GameState { Practice = BossGoal.Core }, true, .01f, tuning);
            mix.Tick(new GameState { Phase = GamePhase.Victory }, false, .01f, tuning);
            mix.Tick(default, false, 12f, tuning);
            var remaining = mix.Boss;
            Assert.That(remaining, Is.EqualTo(.104f).Within(.0001f));
            Assert.That(mix.Tick(new GameState { Phase = GamePhase.GameOver }, false, 2f, tuning), Is.Null);
            Assert.That(mix.Boss, Is.EqualTo(remaining));
            Assert.That(mix.Normal, Is.EqualTo(1f));
        }

        [Test]
        public void AnUnloadedOrPartlyFadedBossNeverSeeksTheAudibleTheme()
        {
            var mix = new BattleMix();
            var tuning = MusicFlow.Tuning.Default;
            var fight = new GameState { Stage = EnemySpawnerAuthoring.DefaultStages.Next(14), BossRemaining = 1 };
            var victory = new GameState { Phase = GamePhase.Victory };
            mix.Tick(fight, false, 4f, tuning);
            Assert.That(mix.Tick(victory, false, .1f, tuning), Is.Null);
            mix.Tick(fight, true, 1f, tuning);
            Assert.That(mix.Tick(victory, false, .1f, tuning), Is.Null);
            Assert.That(mix.Slowdown, Is.InRange(.4f, .5f));
            Assert.That(mix.Tick(victory, false, 1f, tuning), Is.Null);
            Assert.That(mix.Slowdown, Is.Zero);
            Assert.That(mix.Boss, Is.Zero);
            Assert.That(mix.Normal, Is.EqualTo(1f));
            mix.Tick(fight, true, 2f, tuning);
            Assert.That(mix.Tick(victory, false, .1f, tuning), Is.EqualTo(tuning.BossReturnCues[0]));
            Assert.That(mix.Tick(default, false, 2f, tuning), Is.Null);
            Assert.That(mix.Normal, Is.EqualTo(.5f).Within(.0001f));
        }

        [Test]
        public void ObjectiveLineChangesBetweenWarningsBothTargetsPracticeAndLevelProgress()
        {
            using var language = ShippedLanguages.English();
            var hud = new ObjectiveFormatter(language);
            var conditions = manager.GetBuffer<WinConditionElement>(game);
            var state = new GameState();
            var normal = hud.Format(WinMode.Any, conditions, state);
            state.Stage = EnemySpawnerAuthoring.DefaultStages.Next(4);
            Assert.That(hud.Format(WinMode.Any, conditions, state), Is.EqualTo("BOSS INCOMING"));
            state.Stage = EnemySpawnerAuthoring.DefaultStages.Next(14);
            Assert.That(hud.Format(WinMode.Any, conditions, state), Is.EqualTo("MAJOR BOSS INCOMING"));
            state.BossRemaining = 7;
            Assert.That(hud.Format(WinMode.Any, conditions, state), Is.EqualTo("BOSS: CORE 7 HP"));
            state.Stage = EnemySpawnerAuthoring.DefaultStages.Next(9);
            Assert.That(hud.Format(WinMode.Any, conditions, state), Is.EqualTo("BOSS: PARTS LEFT 7"));
            state.Stage = default;
            state.Practice = BossGoal.Dismantle;
            Assert.That(hud.Format(WinMode.Any, conditions, state), Does.StartWith("PRACTICE"));
            state.Practice = BossGoal.None;
            Assert.That(hud.Format(WinMode.Any, conditions, state), Is.EqualTo(normal));
        }

        private GameState ReadRun()
        {
            return manager.GetComponentData<GameState>(game);
        }

        private Entity StageRun(int cleared)
        {
            world.SetTime(new TimeData(1.0, .5f));
            manager.SetComponentData(game, new GameState { RoundsCleared = cleared, Wins = 91, Lives = 3 });
            manager.GetBuffer<WinConditionElement>(game).Clear();
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var entity = config.GetSingletonEntity();
            var initial = new EnemySpawner { Phase = SpawnerPhase.Clearing, RoundBreak = 1f, Random = Random.CreateFromIndex(1) };
            manager.AddComponentData(entity, initial);
            manager.AddComponentData(entity, new InitialEnemySpawner { Value = initial });
            manager.AddComponentData(entity, EnemySpawnerAuthoring.DefaultStages);
            manager.AddComponent<EnemyEntry>(entity);
            return entity;
        }

        private void StepRound()
        {
            Tick<EnemySpawnSystem>();
            Tick<GameRulesSystem>();
            Tick<BossStageSystem>();
            commands.Update();
        }

        private void EnterStage(bool finishEntrance = true)
        {
            using var requests = manager.CreateEntityQuery(typeof(BossRequest));
            for (var i = 0; i < 8; i++)
            {
                Assert.That(requests.IsEmptyIgnoreFilter, Is.True);
                StepRound();
            }

            Assert.That(requests.CalculateEntityCount(), Is.EqualTo(1));
            StepRound();
            Tick<BossSpawnSystem>();
            root = bodies.GetSingletonEntity();
            Assert.That(ReadRun().BossIncoming, Is.False);
            if (finishEntrance)
            {
                for (var i = 0; i < 10 && bodies.GetSingleton<BossBody>().Entrance.Active; i++)
                {
                    Tick<BossMotionSystem>();
                }

                Assert.That(bodies.GetSingleton<BossBody>().Entrance.Active, Is.False);
            }
        }
    }
}
