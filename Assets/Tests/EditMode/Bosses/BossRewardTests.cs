using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rendering;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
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
        public void MinorRewardsFavorOneAndMajorRewardsAlwaysGiveThreeWithReplacement()
        {
            PrepareRewards();
            Start(BossGoal.Core);
            var loot = manager.GetComponentData<BossLoot>(root);
            Assert.That(loot.Choices.Length, Is.EqualTo(3));
            var tuning = EnemySpawnerAuthoring.DefaultBoss.Rewards;
            var counts = new int[4];
            var triples = new int[3];
            for (uint seed = 0; seed < 2048; seed++)
            {
                var key = math.hash(new uint2(421, seed));
                var minor = loot.Roll(key, false, tuning);
                Assert.That(minor.Length, Is.InRange(1, 3));
                counts[minor.Length]++;
                var prizes = loot.Roll(key, true, tuning);
                Assert.That(prizes.Length, Is.EqualTo(3));
                if (prizes[0] == prizes[1] && prizes[1] == prizes[2])
                {
                    triples[(int)manager.GetComponentData<Pickup>(prizes[0]).Kind]++;
                }
            }

            Assert.That(counts[1] / 2048f, Is.EqualTo(.6f).Within(.04f));
            Assert.That(counts[2] / 2048f, Is.EqualTo(.3f).Within(.04f));
            Assert.That(counts[3] / 2048f, Is.EqualTo(.1f).Within(.04f));
            Assert.That(triples, Is.All.Positive);
        }

        [Test]
        public void MinorOddsAreAbsoluteAndTuningThemKeepsTheMajorGuaranteed()
        {
            var settings = EnemySpawnerAuthoring.DefaultBoss.Rewards;
            var counts = new int[4];
            for (var i = 0; i < 1000; i++)
            {
                counts[settings.Count(false, (i + .5f) / 1000f)]++;
            }

            Assert.That(counts, Is.EqualTo(new[] { 0, 600, 300, 100 }));
            settings.MinorTwoChance = 0f;
            settings.MinorThreeChance = 0f;
            Assert.That(settings.Count(false, 0f), Is.EqualTo(1));
            Assert.That(settings.Count(true, .99999f), Is.EqualTo(3));
        }

        [TestCase(3)]
        [TestCase(8)]
        [TestCase(13)]
        [TestCase(28)]
        public void OnlyTheFinishingHitLaunchesCollectiblePrizesWithTrails(int cleared)
        {
            PrepareRewards();
            StageRun(cleared);
            manager.SetComponentData(game, new WinRules { ScoreStep = 50, ScoreBonusPerRound = .25f });
            StepRound();
            EnterStage();
            var total = TotalPartScore(cleared + 1);
            var major = ReadRun().Stage.Major;
            var origin = manager.GetBuffer<BossJoint>(root)[0].Position;
            using var rewards = manager.CreateEntityQuery(typeof(BossReward), typeof(Pickup), typeof(Trail));
            using var targets = parts.ToEntityArray(Allocator.Temp);
            var core = ReadRun().Objective == BossGoal.Core;
            if (core)
            {
                SetPhase(.85f);
                origin = manager.GetBuffer<BossJoint>(root)[0].Position;
                Shoot(Part(BossRole.Core), 1000);
            }
            else
            {
                foreach (var target in targets)
                {
                    Assert.That(rewards.IsEmptyIgnoreFilter, Is.True);
                    Shoot(target, 1000);
                }
            }

            using var prizes = rewards.ToEntityArray(Allocator.Temp);
            Assert.That(ReadRun().Score, Is.EqualTo(total));
            Assert.That(prizes.Length, Is.InRange(major ? 3 : 1, 3));
            foreach (var prize in prizes)
            {
                Assert.That(Position(prize), Is.EqualTo(origin));
                Assert.That(manager.GetComponentData<Pickup>(prize).Life, Is.GreaterThan(3f));
            }

            world.SetTime(new TimeData(1, 1f / 60f));
            for (var i = 0; i < 100; i++)
            {
                Tick<MovementSystem>();
                Tick<BossRewardSystem>();
                Tick<PickupSystem>();
                Tick<TrailSystem>();
                Tick<DeathSystem>();
                commands.Update();
            }

            using var sparks = manager.CreateEntityQuery(typeof(Spark));
            Assert.That(sparks.CalculateEntityCount(), Is.GreaterThan(prizes.Length));
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(CircleCollider), typeof(LocalTransform),
                typeof(Health), typeof(Shield), typeof(WeaponLevel));
            manager.SetComponentData(ship, new Health { Max = 10, Value = 1 });
            manager.SetComponentData(ship, new Shield { PerLevel = 10, Levels = 4 });
            manager.AddBuffer<WeaponLevelStats>(ship).Resize(4, NativeArrayOptions.ClearMemory);
            var expected = new int[3];
            foreach (var prize in prizes)
            {
                var position = Position(prize);
                Assert.That(position.y, Is.LessThan(origin.y));
                Assert.That(math.abs(position.x), Is.LessThan(4.5f));
                expected[(int)manager.GetComponentData<Pickup>(prize).Kind]++;
                manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(position, 0f)));
                Tick<PickupSystem>();
                Tick<DeathSystem>();
                commands.Update();
                Assert.That(manager.Exists(prize), Is.False);
            }

            Assert.That(HealthOf(ship), Is.EqualTo(1 + expected[0]));
            Assert.That(manager.GetComponentData<WeaponLevel>(ship).Level, Is.EqualTo(expected[1]));
            Assert.That(manager.GetComponentData<Shield>(ship).Level, Is.EqualTo(expected[2]));
        }

        [Test]
        public void AwardsScaledModulePointsOnceAndCarriesPrizesPastTheLevelDialog()
        {
            PrepareRewards();
            StageRun(3);
            var effects = manager.CreateEntity(typeof(ScreenShake));
            manager.AddBuffer<ScorePopup>(effects);
            manager.SetComponentData(game, new WinRules { ScoreStep = 50, ScoreBonusPerRound = .25f, MaxPickups = 1 });
            manager.GetBuffer<WinConditionElement>(game).Add(new WinConditionElement { Kind = WinConditionKind.ClearRounds, Target = 5 });
            manager.CreateEntity(typeof(Pickup));
            StepRound();
            EnterStage();
            var run = ReadRun();
            run.NextPowerDropAt = 1000;
            manager.SetComponentData(game, run);
            var projector = Part(BossRole.Projector);
            var price = HealthOf(projector) * EnemySpawnerAuthoring.DefaultBoss.ScorePerHealth;
            Shoot(projector, 1);
            Assert.That(ReadRun().Score, Is.Zero);
            Shoot(projector, 1000);
            var expected = WinConditions.KillScore(price, 4, .25f, 50);
            Assert.That(ReadRun().Score, Is.EqualTo(expected));
            Assert.That(manager.GetBuffer<ScorePopup>(effects)[0].Value, Is.EqualTo(expected));
            using var rewards = manager.CreateEntityQuery(typeof(BossReward));
            Assert.That(rewards.IsEmptyIgnoreFilter, Is.True);
            SetPhase(.85f);
            var core = Part(BossRole.Core);
            var remaining = TotalPartScore(4);
            Shoot(core, 1000);
            Tick<GameRulesSystem>();
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(ReadRun().Kills, Is.EqualTo(2));
            Assert.That(ReadRun().Score, Is.EqualTo(expected + remaining));
            Assert.That(manager.GetBuffer<ScorePopup>(effects).Length, Is.EqualTo(2));
            Assert.That(manager.GetBuffer<ScorePopup>(effects)[1].Value, Is.EqualTo(remaining));
            Assert.That(ReadRun().NextPowerDropAt, Is.EqualTo(1000));
            using var prizes = rewards.ToEntityArray(Allocator.Temp);
            Assert.That(prizes.Length, Is.InRange(1, 3));
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Assert.That(rewards.CalculateEntityCount(), Is.EqualTo(prizes.Length));
            Tick<BossRewardSystem>();
            Assert.That(manager.GetComponentData<BossReward>(prizes[0]).Age, Is.Positive);
            manager.CreateEntity(typeof(RestartRequest));
            Tick<RestartSystem>();
            Assert.That(rewards.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void RushingTheCorePaysEveryPartAndPracticePrizesWaitForContinue()
        {
            PrepareRewards();
            Start(BossGoal.Core);
            manager.SetComponentData(game, new WinRules { ScoreStep = 50, ScoreBonusPerRound = .25f });
            var total = TotalPartScore(0);
            var projector = Part(BossRole.Projector);
            Shoot(projector, HealthOf(projector) - 1);
            SetPhase(.85f);
            Shoot(Part(BossRole.Core), 1000);
            Assert.That(ReadRun().Score, Is.EqualTo(total));
            Assert.That(ReadRun().Kills, Is.EqualTo(1));
            Assert.That(ReadRun().Phase, Is.EqualTo(GamePhase.Victory));
            using var rewards = manager.CreateEntityQuery(typeof(BossReward));
            using var prizes = rewards.ToEntityArray(Allocator.Temp);
            Assert.That(prizes.Length, Is.InRange(1, 3));
            var group = world.CreateSystemManaged<GameplaySystemGroup>();
            group.AddSystemToUpdateList(world.GetOrCreateSystem<BossRewardSystem>());
            group.Update();
            Assert.That(manager.GetComponentData<BossReward>(prizes[0]).Age, Is.Zero);
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            var pause = manager.CreateEntity(typeof(GamePause));
            group.Update();
            Assert.That(manager.GetComponentData<BossReward>(prizes[0]).Age, Is.Zero);
            manager.DestroyEntity(pause);
            group.Update();
            Assert.That(manager.GetComponentData<BossReward>(prizes[0]).Age, Is.Positive);
            manager.CreateEntity(typeof(QuitRequest));
            Tick<QuitSystem>();
            Assert.That(rewards.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void DestroyingTheCorePaysAllUnbrokenModulesEvenWhenAnotherHitLandsOnTheSameStep()
        {
            StageRun(13);
            manager.SetComponentData(game, new WinRules { ScoreStep = 50, ScoreBonusPerRound = .25f });
            StepRound();
            EnterStage();
            SetPhase(.85f);
            var total = TotalPartScore(14);
            var projector = Part(BossRole.Projector);
            var core = Part(BossRole.Core);
            var effects = manager.CreateEntity(typeof(ScreenShake));
            manager.AddBuffer<ScorePopup>(effects);
            foreach (var target in new[] { core, projector, core, projector })
            {
                var shot = manager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
                manager.SetComponentData(shot, manager.GetComponentData<LocalTransform>(target));
                manager.SetComponentData(shot, new CircleCollider { Radius = .01f });
                manager.SetComponentData(shot, new ContactDamage { Value = 1000 });
                manager.SetComponentEnabled<Dead>(shot, false);
            }

            Tick<CollisionSystem>();
            Tick<BossVictorySystem>();
            Tick<DeathSystem>();
            commands.Update();
            var popups = manager.GetBuffer<ScorePopup>(effects);
            Assert.That(popups.Length, Is.EqualTo(2));
            Assert.That(popups[0].Value + popups[1].Value, Is.EqualTo(total));
            Assert.That(ReadRun().Score, Is.EqualTo(total));
            Assert.That(ReadRun().Kills, Is.EqualTo(2));
            Assert.That(ReadRun().RoundsCleared, Is.EqualTo(15));
        }

        [Test]
        public void ThreePrizesFlyApartInsideTheFieldEvenOnAnEdge()
        {
            var settings = EnemySpawnerAuthoring.DefaultBoss.Rewards;
            var field = new float2(4.5f, 8);
            foreach (var start in new[] { new float2(4f, 6), new float2(-4f, -5), float2.zero })
            {
                var previous = -field.x;
                for (var i = 0; i < 3; i++)
                {
                    var flight = BossReward.Launch(settings, start, field, i, 3);
                    for (var j = 0; j <= 100; j++)
                    {
                        var t = j * flight.Duration / 100;
                        var p = start + flight.Offset(t) - new float2(0, 1.5f * t);
                        Assert.That(math.all(math.abs(p) < field), Is.True);
                    }

                    var x = start.x + flight.Offset(flight.Duration).x;
                    Assert.That(x - previous, Is.GreaterThan(.9f));
                    previous = x;
                }
            }
        }

        private int TotalPartScore(int cleared)
        {
            var sum = 0;
            using var modules = parts.ToEntityArray(Allocator.Temp);
            foreach (var module in modules)
            {
                var baseScore = manager.GetComponentData<Health>(module).Max * EnemySpawnerAuthoring.DefaultBoss.ScorePerHealth;
                sum += WinConditions.KillScore(baseScore, cleared, .25f, 50);
            }

            return sum;
        }

        private void PrepareRewards()
        {
            var drop = new Drop
            {
                HealthPrefab = RewardPrefab(PickupKind.Health),
                PowerPrefab = RewardPrefab(PickupKind.Power),
                ShieldPrefab = RewardPrefab(PickupKind.Shield),
            };
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var owner = config.GetSingletonEntity();
            var entry = manager.GetBuffer<EnemyPrefabElement>(owner)[0];
            manager.AddComponentData(entry.Prefab, drop);
            var spark = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(Spark));
            manager.SetComponentData(spark, LocalTransform.Identity);
            manager.AddComponentData(entry.Prefab, new Explosion { SparkPrefab = spark });
            manager.GetBuffer<EnemyPrefabElement>(owner).Add(entry);
        }

        private Entity RewardPrefab(PickupKind kind)
        {
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(Pickup), typeof(LocalTransform), typeof(Velocity),
                typeof(CircleCollider), typeof(Dead), typeof(SpriteHidden));
            manager.SetComponentData(prefab, new Pickup { Kind = kind, Life = 3f, Amount = 1 });
            manager.SetComponentData(prefab, LocalTransform.Identity);
            manager.SetComponentData(prefab, new Velocity { Value = new float2(0, -1.5f) });
            manager.SetComponentData(prefab, new CircleCollider { Radius = .45f });
            manager.SetComponentEnabled<Dead>(prefab, false);
            manager.SetComponentEnabled<SpriteHidden>(prefab, false);
            return prefab;
        }
    }
}
