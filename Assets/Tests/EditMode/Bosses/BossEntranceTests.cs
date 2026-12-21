using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [TestCase(3, EntranceKind.Walk)]
        [TestCase(8, EntranceKind.Dissolve)]
        [TestCase(13, EntranceKind.Grow)]
        [TestCase(18, EntranceKind.Glitch)]
        [TestCase(28, EntranceKind.Grow)]
        [TestCase(33, EntranceKind.Hover)]
        public void EntranceHoldsFireHatchingAndBothSidesOfContactUntilTheLastBeat(int cleared, EntranceKind kind)
        {
            var config = StageRun(cleared);
            var settings = manager.GetComponentData<BossSettings>(config);
            settings.FirstShot = 0f;
            settings.Swarm.FirstBeat = 0f;
            settings.Swarm.PairChance = 1f;
            manager.SetComponentData(config, settings);
            var effects = manager.CreateEntity(typeof(ScreenShake), typeof(Shockwave));
            var player = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(player, new CircleCollider { Radius = .1f });
            manager.SetComponentData(player, new Health { Value = 3, Max = 3 });
            StepRound();
            EnterStage(false);
            var entry = bodies.GetSingleton<BossBody>().Entrance;
            Assert.That(entry.Kind, Is.EqualTo(kind));
            var target = Part(BossRole.Drive);
            var hp = HealthOf(target);
            var bullet = manager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform), typeof(CircleCollider),
                typeof(ContactDamage), typeof(Dead));
            manager.SetComponentEnabled<Dead>(bullet, false);
            manager.SetComponentData(bullet, new ContactDamage { Value = 1 });
            manager.SetComponentData(bullet, new CircleCollider { Radius = .1f });
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            using var minions = manager.CreateEntityQuery(typeof(Minion));
            world.SetTime(new TimeData(1, .05f));
            for (var step = 0; step < 100 && entry.Active; step++)
            {
                var pose = manager.GetComponentData<LocalTransform>(target);
                manager.SetComponentData(player, pose);
                manager.SetComponentData(bullet, pose);
                Tick<EmitterSystem>();
                Tick<CollisionSystem>();
                Tick<BossSwarmSystem>();
                commands.Update();
                Assert.That(manager.IsComponentEnabled<Dead>(bullet), Is.False);
                Assert.That(HealthOf(target), Is.EqualTo(hp));
                Assert.That(HealthOf(player), Is.EqualTo(3));
                Assert.That(bullets.IsEmptyIgnoreFilter && minions.IsEmptyIgnoreFilter, Is.True);
                Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(SpecialKind.None));
                Assert.That(manager.GetComponentData<BossArm>(root).Intent, Is.EqualTo(ArmIntent.None));
                Assert.That(bodies.GetSingleton<BossBody>().Route.Clock, Is.EqualTo(-settings.Routes.FirstMove));
                Tick<BossMotionSystem>();
                entry = bodies.GetSingleton<BossBody>().Entrance;
            }

            Assert.That(entry.Active, Is.False);
            Assert.That(manager.IsComponentEnabled<BossForming>(target), Is.False);
            var tuning = settings.Entrance;
            var shake = manager.GetComponentData<ScreenShake>(effects).Trauma;
            Assert.That(shake, Is.EqualTo(entry.Growing ? tuning.SlamShake : tuning.MinorShake));
            Assert.That(manager.GetComponentData<Shockwave>(effects).Active, Is.EqualTo(entry.Growing));
            manager.SetComponentData(bullet, manager.GetComponentData<LocalTransform>(target));
            Tick<CollisionSystem>();
            Assert.That(manager.IsComponentEnabled<Dead>(bullet), Is.True);
            Assert.That(HealthOf(target), Is.EqualTo(hp - 1));
            Tick<EmitterSystem>();
            commands.Update();
            Assert.That(bullets.CalculateEntityCount(), Is.Positive);
        }

        [Test]
        public void MajorImpactsSendTwoSafeWavesAcrossTheScrollingGridWithoutTurningCellsInsideOut()
        {
            StageRun(13);
            var field = AddGrid(.6f);
            var effects = manager.CreateEntity(typeof(ScreenShake), typeof(Shockwave));
            manager.CreateSingleton(new ShockwaveSettings { Speed = 8f, MaxRadius = 24f, GridBand = 1.5f, GridKick = 35f });
            StepRound();
            EnterStage(false);
            world.SetTime(new TimeData(1, 1f / 60f));
            var prior = 0f;
            var peaks = 0;
            var displacement = 0f;
            for (var frame = 0; frame < 250; frame++)
            {
                Tick<BossMotionSystem>();
                Tick<ShockwaveSystem>();
                Tick<GridSystem>();
                var wave = manager.GetComponentData<Shockwave>(effects);
                Assert.That(wave.Active && wave.Entrance, Is.True);
                Assert.That(ShockwaveSystem.Reached(wave, wave.Origin), Is.False);
                var grid = manager.GetComponentData<Grid>(field);
                var offsets = manager.GetBuffer<GridDisplacement>(field);
                Assert.That(MinimumArea(grid, offsets), Is.Positive, $"Frame {frame}");
                peaks += wave.Radius < prior || frame == 0 ? 1 : 0;
                prior = wave.Radius;
                displacement = math.max(displacement, math.length(OffsetAt(field, new float2(0f, -1.5f))));
            }

            Assert.That(peaks, Is.EqualTo(2));
            Assert.That(displacement, Is.GreaterThan(.5f));
        }

        [Test]
        public void RetryDuringGrowthLeavesNoDormantPartsOrDelayedSalvo()
        {
            StageRun(13);
            StepRound();
            EnterStage(false);
            Tick<BossMotionSystem>();
            manager.CreateEntity(typeof(RestartRequest));
            Tick<RestartSystem>();
            Tick<EmitterSystem>();
            commands.Update();
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            Assert.That(bullets.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);
            Assert.That(ReadRun().Stage.Active, Is.False);
        }

        [Test]
        public void PracticeKeepsImmediateControl()
        {
            Start(BossGoal.Core);
            Assert.That(bodies.GetSingleton<BossBody>().Entrance.Kind, Is.EqualTo(EntranceKind.None));
            Assert.That(manager.HasComponent<BossForming>(Part(BossRole.Drive)), Is.False);
        }
    }

    internal partial class BossGeneratorTests
    {
        [Test]
        public void WalkerPlantsAlternateFeetAndMeetsTheFirstCombatPose()
        {
            var body = BossGenerator.Build(19, BossGoal.Core, Field, Settings, joints);
            var solved = joints.AsNativeArray().ToArray();
            var stage = new BossStage { Number = 1 };
            body.Entrance = BossEntrance.Begin(body, stage, Settings.Entrance, joints, Field.y);
            var entry = body.Entrance;
            entry.Animate(ref body, joints, Settings.Entrance);
            Assert.That(joints[0].Position.y, Is.GreaterThan(body.Origin.y));
            var previous = joints.AsNativeArray().ToArray();
            var planted = 0;
            for (var step = 0; step < 220 && body.Entrance.Active; step++)
            {
                body.Entrance.Advance(1f / 60f, Settings.Entrance);
                entry = body.Entrance;
                entry.Animate(ref body, joints, Settings.Entrance);
                for (var i = 1; i < joints.Length; i++)
                {
                    var joint = joints[i];
                    if (joint.StepGroup != 0 && joint.Lift == 0f && previous[i].Lift == 0f &&
                        math.distance(joint.Position, previous[i].Position) < .0001f)
                    {
                        planted |= joint.StepGroup < 0 ? 1 : 2;
                    }

                    previous[i] = joint;
                }
            }

            Assert.That(planted, Is.EqualTo(3));
            Assert.That(entry.Active, Is.False);
            for (var i = 0; i < joints.Length; i++)
            {
                Assert.That(math.distance(solved[i].Position, joints[i].Position), Is.LessThan(.00001f));
            }
        }

        [Test]
        public void OnlyWalkersCanStepIntoTheFieldAndOnlyMajorsGrow()
        {
            for (uint seed = 0; seed < 128; seed++)
            {
                Assert.That(BossEntrance.Select(seed, true, false), Is.EqualTo(EntranceKind.Grow));
                Assert.That(BossEntrance.Select(seed, true, true), Is.EqualTo(EntranceKind.Grow));
                Assert.That(BossEntrance.Select(seed, false, false), Is.Not.EqualTo(EntranceKind.Walk));
                Assert.That(BossEntrance.Select(seed, false, true), Is.Not.EqualTo(EntranceKind.Grow));
            }
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void GrowthTravelsFromParentToChildInMirroredPairsAndFinishesOnTheSolvedPose(BossGoal goal)
        {
            var stage = new BossStage { Number = 3, Major = true };
            for (uint seed = 1; seed <= 64; seed++)
            {
                var body = BossGenerator.Build(seed, goal, Field, Settings, joints, true);
                var solved = joints.AsNativeArray().ToArray();
                var entry = BossEntrance.Begin(body, stage, Settings.Entrance, joints, Field.y);
                entry.Animate(ref body, joints, Settings.Entrance);
                foreach (var joint in joints)
                {
                    Assert.That(joint.Size, Is.Zero);
                    Assert.That(joint.Position, Is.EqualTo(joints[0].Position));
                }

                var landed = 0;
                for (var frame = 0; frame < 32 && entry.Active; frame++)
                {
                    entry.Advance(Settings.Entrance.MajorBeatSeconds * .25f, Settings.Entrance);
                    entry.Animate(ref body, joints, Settings.Entrance);
                    var sockets = 0;
                    foreach (var joint in joints)
                    {
                        if (joint.Parent >= 0 && joint.Size > joints[joint.Parent].Size + .0001f)
                        {
                            Assert.Fail($"Seed {seed}: link extended before its parent.");
                        }

                        if (joint.Pair > 0 && joint.Role != BossRole.Frame && entry.Landed(joint.Pair))
                        {
                            Assert.That(joint.Size, Is.EqualTo(1f));
                            sockets++;
                        }
                    }

                    Assert.That(sockets, Is.Zero.Or.EqualTo(2));
                    landed += sockets;
                }

                Assert.That(entry.Active, Is.False);
                Assert.That(landed, Is.EqualTo(body.Fallback ? 6 : 8));
                for (var i = 0; i < joints.Length; i++)
                {
                    Assert.That(math.distance(solved[i].Position, joints[i].Position), Is.LessThan(.00001f));
                    Assert.That(joints[i].Size, Is.EqualTo(1f));
                    Assert.That(joints[i].Turn, Is.EqualTo(solved[i].Turn));
                }
            }
        }
    }
}
