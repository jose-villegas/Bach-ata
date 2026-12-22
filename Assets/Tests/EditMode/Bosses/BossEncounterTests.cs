using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Pickups;
using BachAta.Player;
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
        private World world;
        private EntityManager manager;
        private EndFixedStepSimulationEntityCommandBufferSystem commands;
        private Entity game;
        private Entity root;
        private EntityQuery bodies;
        private EntityQuery parts;
        private EntityQuery guns;

        [SetUp]
        public void SetUp()
        {
            world = new World("BossEncounterTest");
            manager = world.EntityManager;
            commands = world.CreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
            world.SetTime(new TimeData(1.0, 1f / 60f));
            game = manager.CreateSingleton(new GameState { Phase = GamePhase.Ready });
            manager.AddComponentData(game, new InitialGameState { Value = new GameState { Lives = 3 } });
            manager.AddComponentData(game, new WinRules { Mode = WinMode.Any });
            manager.AddBuffer<WinConditionElement>(game).Add(new WinConditionElement { Kind = WinConditionKind.SurviveSeconds, Target = 1 });
            manager.CreateSingleton(new Playfield { HalfExtents = new float2(4.5f, 8f) });
            var settings = manager.CreateSingleton(EnemySpawnerAuthoring.DefaultBoss);
            manager.AddComponentData(settings, BossPlating.Default);
            var bullet = manager.CreateEntity(typeof(Prefab), typeof(LocalTransform), typeof(Velocity), typeof(EnemyBulletTag));
            var prefab = manager.CreateEntity(typeof(Prefab), typeof(Emitter));
            manager.SetComponentData(prefab, new Emitter { BulletPrefab = bullet, BulletSpeed = 5f });
            manager.AddBuffer<EnemyPrefabElement>(settings).Add(new EnemyPrefabElement { Prefab = prefab });
            bodies = manager.CreateEntityQuery(typeof(BossBody));
            parts = manager.CreateEntityQuery(typeof(BossPart));
            guns = manager.CreateEntityQuery(typeof(BossPart), typeof(Emitter));
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [TestCase(5, BossRole.Drive, 35)]
        [TestCase(5, BossRole.Projector, 40)]
        [TestCase(5, BossRole.Fan, 45)]
        [TestCase(5, BossRole.Brood, 48)]
        [TestCase(10, BossRole.Aimed, 40)]
        [TestCase(15, BossRole.Spiral, 79)]
        [TestCase(60, BossRole.Spiral, 107)]
        public void OuterModulePaysForItsFullHealthOnlyOnTheLastHit(int round, BossRole role, int hp)
        {
            StageRun(round - 2);
            StepRound();
            EnterStage();
            var target = Part(role);
            Assert.That(manager.GetComponentData<Health>(target).Max, Is.EqualTo(hp));
            Shoot(target, hp - 1);
            Assert.That(HealthOf(target), Is.EqualTo(1));
            Assert.That(ReadRun().Score, Is.Zero);
            Shoot(target, 1);
            Assert.That(manager.Exists(target), Is.False);
            Assert.That(ReadRun().Score, Is.EqualTo(hp * EnemySpawnerAuthoring.DefaultBoss.ScorePerHealth));
        }

        [Test]
        public void ProjectorsExtendTheWindowAndCoreKillShutsDownEverything()
        {
            Start(BossGoal.Core);
            var core = Part(BossRole.Core);
            var hp = HealthOf(core);
            Assert.That(hp, Is.EqualTo(120));
            var first = Part(BossRole.Projector);
            SetPhase(0.5f);
            Shoot(core, 1000);
            Assert.That(HealthOf(core), Is.EqualTo(hp), "the shield eats the shot");
            Shoot(first, 1);
            Assert.That(HealthOf(first), Is.EqualTo(EnemySpawnerAuthoring.DefaultBoss.Projector.Health - 1));
            Shoot(first, 1000);
            SetPhase(0.5f);
            Shoot(core, 1);
            Assert.That(HealthOf(core), Is.EqualTo(hp - 1));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(hp - 1));
            SetPhase(0.1f);
            Shoot(core, 1);
            Assert.That(HealthOf(core), Is.EqualTo(hp - 1));
            Shoot(Part(BossRole.Projector), 1000);
            SetPhase(0.1f);
            Shoot(core, 1000);
            Assert.That(manager.GetComponentData<GameState>(game).Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(parts.IsEmptyIgnoreFilter && bodies.IsEmptyIgnoreFilter, Is.True);

            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Tick<BossSpawnSystem>();
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(20));
            Assert.That(manager.GetComponentData<GameState>(game).Practice, Is.EqualTo(BossGoal.Core));
        }

        [TestCase(19)]
        [TestCase(25)]
        [TestCase(26)]
        [TestCase(27)]
        [TestCase(28)]
        public void DismantleStopsIndividualGunsAndDrivesAndNeedsTheLastTarget(int seed)
        {
            Start(BossGoal.Dismantle, (uint)seed);
            var total = parts.CalculateEntityCount();
            var gunCount = guns.CalculateEntityCount();
            var gun = Part(BossRole.Aimed);
            var emitter = manager.GetComponentData<Emitter>(gun);
            Assert.That(emitter.Pattern, Is.EqualTo(EmitterPattern.Aimed));
            emitter.Timer = 0f;
            manager.SetComponentData(gun, emitter);
            Tick<EmitterSystem>();
            commands.Update();
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            Assert.That(bullets.CalculateEntityCount(), Is.EqualTo(1));
            Shoot(gun, 1000);
            Assert.That(guns.CalculateEntityCount(), Is.EqualTo(gunCount - 1));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(total - 1));
            Shoot(Part(BossRole.Drive), 1000);
            SetPhase(0.25f);
            Assert.That(bodies.GetSingleton<BossBody>().Travel, Is.LessThan(EnemySpawnerAuthoring.DefaultBoss.Travel));
            using var remaining = parts.ToEntityArray(Allocator.Temp);
            Assert.That(remaining.Length, Is.EqualTo(total - 2));
            foreach (var target in remaining)
            {
                Assert.That(manager.GetComponentData<GameState>(game).IsPlaying, Is.True);
                Shoot(target, 1000);
            }

            Assert.That(manager.GetComponentData<GameState>(game).Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(bodies.IsEmptyIgnoreFilter, Is.True);
        }

        [TestCase(19)]
        [TestCase(25)]
        [TestCase(26)]
        [TestCase(27)]
        [TestCase(28)]
        public void CoreCanBeRushedAndPracticeIgnoresRegularWinConditions(int seed)
        {
            Start(BossGoal.Core, (uint)seed);
            var state = manager.GetComponentData<GameState>(game);
            state.ElapsedSeconds = 120f;
            manager.SetComponentData(game, state);
            Tick<GameRulesSystem>();
            Assert.That(manager.GetComponentData<GameState>(game).IsPlaying, Is.True);
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1000);
            Assert.That(manager.GetComponentData<GameState>(game).Phase, Is.EqualTo(GamePhase.Victory));
            Assert.That(guns.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void ContinuingGrowsAnotherCreatureAndRetryRestoresTheStartingSkeleton()
        {
            Start(BossGoal.Core, 26);
            var first = manager.GetBuffer<BossJoint>(root).AsNativeArray().ToArray();
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1000);
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Tick<BossSpawnSystem>();
            var next = bodies.GetSingleton<BossBody>();
            Assert.That(next.Seed, Is.EqualTo(27));
            Assert.That(next.Fallback, Is.False);

            Start(BossGoal.Core);
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(26));
            var replay = manager.GetBuffer<BossJoint>(root);
            Assert.That(replay.Length, Is.EqualTo(first.Length));
            for (var i = 0; i < replay.Length; i++)
            {
                Assert.That(replay[i].Trait, Is.EqualTo(first[i].Trait));
                Assert.That(replay[i].Offset, Is.EqualTo(first[i].Offset));
            }
        }

        [Test]
        public void LargeConfiguredSeedAdvancesAndRetryReturnsThereAfterContinuing()
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.FirstSeed = uint.MaxValue - 1;
            settings.Core.Health = 0;
            config.SetSingleton(settings);
            Start(BossGoal.Core);
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(settings.FirstSeed));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(1));
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1);
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Tick<BossSpawnSystem>();
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(uint.MaxValue));
            Start(BossGoal.Core);
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(settings.FirstSeed));
        }

        [Test]
        public void QuitClearsTheWholeEncounterEvenWithoutTheEffectsSingleton()
        {
            Start(BossGoal.Dismantle);
            manager.CreateEntity(typeof(QuitRequest));
            Tick<QuitSystem>();
            Assert.That(bodies.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter, Is.True);
            var state = manager.GetComponentData<GameState>(game);
            Assert.That(state.Phase, Is.EqualTo(GamePhase.Ready));
            Assert.That(state.Practice, Is.EqualTo(BossGoal.None));
            Assert.That(state.BossRemaining, Is.Zero);

            manager.CreateSingleton(new RestartRequest { Wins = 3 });
            Tick<RestartSystem>();
            Tick<BossSpawnSystem>();
            Assert.That(bodies.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter, Is.True);
            Assert.That(manager.GetComponentData<GameState>(game).Wins, Is.EqualTo(3));
        }

        [Test]
        public void ProjectorInterceptionsSpendProjectorHealthAndFollowTheCore()
        {
            PrepareArm(ArmIntent.Guard);
            var guard = Land();
            var core = Part(BossRole.Core);
            var projectorHealth = HealthOf(guard.Owner);
            Assert.That(guard.Target.x, Is.EqualTo(manager.GetComponentData<LocalTransform>(core).Position.x));
            Assert.That(guard.Target.y, Is.LessThan(manager.GetComponentData<LocalTransform>(core).Position.y));
            ShootAt(LocalTransform.FromPosition(new float3(guard.Target, 0)), 4);
            Assert.That(HealthOf(guard.Owner), Is.EqualTo(projectorHealth - 4));
            Assert.That(HealthOf(core), Is.EqualTo(EnemySpawnerAuthoring.DefaultBoss.Core.Health));
            Shoot(guard.Owner, 1000);
            Assert.That(manager.GetComponentData<BossArm>(root).Intent, Is.EqualTo(ArmIntent.None));
        }

        [Test]
        public void StrikeLocksDuringWarningAndCannotHitADodge()
        {
            var ship = PrepareArm(ArmIntent.Strike);
            var warning = manager.GetComponentData<BossArm>(root);
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            var dodge = warning.Target + new float2(1.5f, 0f);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(dodge, 0)));
            var strike = Land();
            Assert.That(strike.Target, Is.EqualTo(warning.Target));
            Assert.That(math.distance(strike.Link(1), strike.Target), Is.LessThan(1e-5f));
            Assert.That(strike.Link(0), Is.EqualTo(strike.Shoulder));
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            Tick<BossMotionSystem>();
            Assert.That(manager.GetComponentData<BossArm>(root).Landed, Is.False);
        }

        [Test]
        public void DestroyingTheStrikingGunOnContactCancelsTheHitAndGridImpulse()
        {
            var ship = PrepareArm(ArmIntent.Strike);
            var strike = Land();
            Shoot(strike.Owner, 1000);
            var arm = manager.GetComponentData<BossArm>(root);
            Assert.That(arm.Landed || arm.Active, Is.False);
            Assert.That(HealthOf(ship), Is.EqualTo(3));
        }

        [TestCase(ArmIntent.Pin, false)]
        [TestCase(ArmIntent.Strike, false)]
        [TestCase(ArmIntent.Strike, true)]
        public void ContactCostsOneHitOrShieldPointPerAction(ArmIntent intent, bool shielded)
        {
            var ship = PrepareArm(intent);
            var attack = Land();
            var point = attack.Target + new float2(0f, attack.HalfLength);
            if (intent == ArmIntent.Pin)
            {
                Assert.That(attack.Touches(manager.GetComponentData<LocalTransform>(ship).Position.xy, 0.1f), Is.False);
                Assert.That(attack.HalfLength, Is.Positive);
            }

            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(point, 0)));
            manager.AddComponentData(ship, new Shield { Points = shielded ? 2 : 0, Level = 1 });
            Tick<CollisionSystem>();
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(shielded ? 3 : 2));
            Assert.That(manager.GetComponentData<Shield>(ship).Points, Is.EqualTo(shielded ? 1 : 0));
            Assert.That(manager.GetComponentData<BossArm>(root).Spent, Is.True);
        }

        [Test]
        public void PinExcludesTheCrossingRouteOnlyDuringItsHold()
        {
            PrepareArm(ArmIntent.Pin);
            var pin = Land();
            var start = pin.Target - new float2(1f, 0f);
            var options = DodgeOptions.Create(start, 10f, 4f, 3f, 0.1f, 0f, 0.5f);
            var all = options.Mask;
            pin.Age = 0f;
            options.Exclude(pin);
            Assert.That(options.Mask, Is.EqualTo(all));
            pin.Age = pin.Action.Warning;
            options.Exclude(pin);
            Assert.That(options.Mask, Is.Not.Zero.And.Not.EqualTo(all));
            Assert.That(new DodgePath(start, new float2(4, 0), 0f, 0.5f).Crosses(pin, 0.1f), Is.True);
            Assert.That(new DodgePath(start, new float2(-4, 0), 0f, 0.5f).Crosses(pin, 0.1f), Is.False);
        }

        [TestCase(ArmIntent.Guard)]
        [TestCase(ArmIntent.Pin)]
        [TestCase(ArmIntent.Strike)]
        public void ArmMovesSpringGridAndReleasesItAfterRecovery(ArmIntent intent)
        {
            PrepareArm(intent);
            var arm = Land();
            var grid = manager.CreateSingleton(new Grid
            {
                Origin = arm.Target - new float2(3f, 3f), Spacing = 0.5f, Columns = 13, Rows = 13,
                Stiffness = 60f, Damping = 2.5f, Anchor = 4f,
            });
            manager.AddBuffer<GridDisplacement>(grid).Resize(169, NativeArrayOptions.ClearMemory);
            manager.AddBuffer<GridVelocity>(grid).Resize(169, NativeArrayOptions.ClearMemory);
            Tick<GridSystem>();
            var moved = manager.GetBuffer<GridDisplacement>(grid)[85].Value;
            Assert.That(math.length(moved), Is.Positive);
            var point = arm.Target + new float2(0.5f, 0f);
            var velocity = float2.zero;
            var held = GridSystem.ArmPressure(arm, point, ref velocity);
            Assert.That(velocity.x, Is.Positive);
            Assert.That(held.x > 0f, Is.EqualTo(intent == ArmIntent.Strike));
            arm.Landed = false;
            arm.Age = arm.Action.Warning * 0.8f;
            velocity = float2.zero;
            Assert.That(GridSystem.ArmPressure(arm, point, ref velocity).x, Is.Negative);
            Assert.That(velocity, Is.EqualTo(float2.zero));
            arm.Age = arm.Action.Warning + arm.Action.Hold + arm.Retract + 0.1f;
            Assert.That(GridSystem.ArmPressure(arm, point, ref velocity), Is.EqualTo(float2.zero));
        }

        [Test]
        public void LongPlatesLoadTheWholeSpanAndOverlappingArmorHasBoundedSag()
        {
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            var field = new Grid { Origin = new float2(-4f, -2f), Spacing = 0.5f, Columns = 17, Rows = 9, Scroll = 0.25f };
            using var loads = new NativeArray<float3>(field.Count, Allocator.Temp);
            var job = new BossWeightJob { Settings = settings, Grid = field, Loads = loads };
            var a = new float2(-2f, -0.25f);
            var b = new float2(2f, -0.25f);
            var middle = 4 * field.Columns + 8;
            job.Press(new BossSpan(a, b, 0.2f, 0f), 1f);
            var thin = BossWeightJob.Offset(loads[middle]);
            Assert.That(thin.y, Is.Negative);
            Assert.That(math.abs(thin.x), Is.LessThan(1e-5f));
            Assert.That(loads[middle - 4].x, Is.Positive);
            Assert.That(loads[middle + 4].x, Is.Negative);
            Assert.That(loads[middle + 8], Is.EqualTo(float3.zero));

            var thick = new BossSpan(a, b, -0.85f, 0f);
            var first = loads[middle];
            job.Press(thick, 1f);
            Assert.That(BossWeightJob.Offset(loads[middle] - first).y, Is.LessThan(thin.y));
            for (var i = 0; i < 50; i++)
            {
                job.Press(thick, 1f);
            }

            Assert.That(BossWeightJob.Offset(loads[middle]).y, Is.InRange(-settings.Weight.Sag, thin.y));
        }

        [TestCase(19)]
        [TestCase(20)]
        [TestCase(21)]
        [TestCase(22)]
        [TestCase(23)]
        [TestCase(24)]
        [TestCase(25)]
        [TestCase(26)]
        [TestCase(27)]
        [TestCase(28)]
        public void PassiveFrameAloneDentsTheScrollingGridWithoutFoldingRows(int seed)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.FirstSeed = (uint)seed;
            settings.Weight.Modules = 0f;
            config.SetSingleton(settings);
            Start(BossGoal.Dismantle);
            var grid = AddGrid(0.6f);
            var peak = 0f;
            var gap = 0.5f;
            for (var step = 0; step < 180; step++)
            {
                Tick<BossMotionSystem>();
                Tick<GridSystem>();
                var offsets = manager.GetBuffer<GridDisplacement>(grid);
                for (var i = 23; i < offsets.Length; i++)
                {
                    var d = offsets[i].Value;
                    peak = math.max(peak, -d.y);
                    gap = math.min(gap, 0.5f + d.y - offsets[i - 23].Value.y);
                    if (i % 23 != 0)
                    {
                        gap = math.min(gap, 0.5f + d.x - offsets[i - 1].Value.x);
                    }
                }
            }

            Assert.That(peak, Is.GreaterThan(0.25f));
            Assert.That(gap, Is.Positive);
            Assert.That(manager.GetComponentData<BossArm>(root).Intent, Is.EqualTo(ArmIntent.None));
        }

        [TestCase(BossRole.Projector)]
        [TestCase(BossRole.Brood)]
        public void LosingOneModuleReleasesOnlyItsOwnPatch(BossRole role)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Weight.Armor = 0f;
            settings.Weight.Pull = 0f;
            settings.Weight.SettleSeconds = 0f;
            settings.Swarm.PairChance = 1f;
            config.SetSingleton(settings);
            Start(BossGoal.Core);
            // Both groups of feet are grounded at the handoff between strides.
            SetPhase(0.0625f);
            var grid = AddGrid(0f);
            var first = Part(role);
            var released = Nearest(grid, manager.GetComponentData<LocalTransform>(first).Position.xy);
            Settle(grid);
            Assert.That(manager.GetBuffer<GridDisplacement>(grid)[released].Value.y, Is.LessThan(-0.1f));
            Shoot(first, 1000);
            var other = Nearest(grid, manager.GetComponentData<LocalTransform>(Part(BossRole.Projector)).Position.xy);
            Settle(grid);
            var offsets = manager.GetBuffer<GridDisplacement>(grid);
            Assert.That(math.abs(offsets[released].Value.y), Is.LessThan(0.025f));
            Assert.That(offsets[other].Value.y, Is.LessThan(-0.1f));
        }

        [Test]
        public void WingedCreatureTransfersGridPressureBetweenItsFeet()
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.FirstSeed = 171;
            settings.Weight.Armor = 0f;
            settings.Weight.Pull = 0f;
            settings.Weight.SettleSeconds = 0f;
            settings.Weight.Spread = 0.6f;
            config.SetSingleton(settings);
            Start(BossGoal.Core);
            var grid = AddGrid(0f);
            for (var step = 0; step < 2; step++)
            {
                SetPhase(step * 0.125f);
                Settle(grid);
                var pressed = 0;
                var released = 0;
                foreach (var joint in manager.GetBuffer<BossJoint>(root))
                {
                    if (joint.StepGroup == 0 || joint.Part == Entity.Null)
                    {
                        continue;
                    }

                    var point = Nearest(grid, joint.Position);
                    var sag = -manager.GetBuffer<GridDisplacement>(grid)[point].Value.y;
                    if (joint.Lift > 0.9f)
                    {
                        Assert.That(sag, Is.LessThan(0.03f));
                        released++;
                    }
                    else
                    {
                        Assert.That(sag, Is.GreaterThan(0.04f));
                        pressed++;
                    }
                }

                Assert.That(pressed, Is.EqualTo(2));
                Assert.That(released, Is.EqualTo(2));
            }
        }

        [Test]
        public void TheReachingArmBendsSpringsFarFromTheHandAndShoulder()
        {
            PrepareArm(ArmIntent.Strike);
            var arm = Land();
            arm.Landed = false;
            arm.Action.PullRadius = 0f;
            manager.SetComponentData(root, arm);
            var grid = AddGrid(0f);
            var middle = Nearest(grid, arm.Link(0.6f));
            Settle(grid);
            Assert.That(manager.GetBuffer<GridDisplacement>(grid)[middle].Value.y, Is.LessThan(-0.04f));
        }

        [Test]
        public void RamAndLifeLossWaveCannotEraseModulesAndRestartRestoresThem()
        {
            Start(BossGoal.Core);
            var drive = Part(BossRole.Drive);
            var pose = manager.GetComponentData<LocalTransform>(drive);
            var player = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(player, pose);
            manager.SetComponentData(player, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(player, new Health { Value = 3 });
            Tick<CollisionSystem>();
            Assert.That(HealthOf(player), Is.EqualTo(2));
            Assert.That(manager.IsComponentEnabled<Dead>(drive), Is.False);
            manager.CreateSingleton(Shockwave.At(pose.Position.xy));
            manager.CreateSingleton(new ShockwaveSettings { Speed = 60f, MaxRadius = 24f });
            Tick<ShockwaveSystem>();
            Assert.That(manager.IsComponentEnabled<Dead>(drive), Is.False);
            var before = parts.CalculateEntityCount();
            Shoot(drive, 1000);
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(before - 1));
            Start(BossGoal.Core);
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(before));
            Assert.That(bodies.GetSingleton<BossBody>().Seed, Is.EqualTo(19));
            manager.CreateEntity(typeof(QuitRequest));
            Tick<QuitSystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(bodies.IsEmptyIgnoreFilter && parts.IsEmptyIgnoreFilter, Is.True);
            Assert.That(manager.GetComponentData<GameState>(game).Practice, Is.EqualTo(BossGoal.None));
        }

        private Entity AddGrid(float speed)
        {
            var field = new Grid
            {
                Origin = new float2(-5.5f, -9f), Spacing = 0.5f, Columns = 23, Rows = 38,
                ScrollSpeed = speed, Stiffness = 60f, Damping = 2.5f, Anchor = 4f,
            };
            var entity = manager.CreateSingleton(field);
            manager.AddBuffer<GridDisplacement>(entity).Resize(field.Count, NativeArrayOptions.ClearMemory);
            manager.AddBuffer<GridVelocity>(entity).Resize(field.Count, NativeArrayOptions.ClearMemory);
            return entity;
        }

        private int Nearest(Entity entity, float2 point)
        {
            var field = manager.GetComponentData<Grid>(entity);
            var cell = (int2)math.round(field.ToGrid(point));
            return cell.y * field.Columns + cell.x;
        }

        private void Settle(Entity grid)
        {
            Assert.That(manager.GetComponentData<Grid>(grid).ScrollSpeed, Is.Zero);
            for (var step = 0; step < 240; step++)
            {
                Tick<GridSystem>();
            }
        }

        private Entity PrepareArm(ArmIntent intent)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Arms.FirstMove = 0;
            settings.Swarm.Count = 0;
            settings.Arms.Guard.Weight = intent == ArmIntent.Guard ? 1 : 0;
            settings.Arms.Pin.Weight = intent == ArmIntent.Pin ? 1 : 0;
            settings.Arms.Strike.Weight = intent == ArmIntent.Strike ? 1 : 0;
            config.SetSingleton(settings);
            Start(BossGoal.Core);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0f, -5f, 0f)));
            manager.SetComponentData(ship, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(ship, new Health { Value = 3 });
            Tick<BossMotionSystem>();
            var arm = manager.GetComponentData<BossArm>(root);
            Assert.That(arm.Intent, Is.EqualTo(intent));
            Assert.That(arm.Active, Is.False);
            return ship;
        }

        private BossArm Land()
        {
            for (var i = 0; i < 120; i++)
            {
                Tick<BossMotionSystem>();
                var arm = manager.GetComponentData<BossArm>(root);
                if (arm.Landed)
                {
                    return arm;
                }
            }

            Assert.Fail("Arm did not land");
            return default;
        }

        private void Start(BossGoal goal, uint? seed = null)
        {
            if (seed.HasValue)
            {
                using var config = manager.CreateEntityQuery(typeof(BossSettings));
                var settings = config.GetSingleton<BossSettings>();
                settings.FirstSeed = seed.Value;
                config.SetSingleton(settings);
            }

            manager.CreateSingleton(new RestartRequest { Practice = goal, Wins = 57 });
            Tick<RestartSystem>();
            Tick<BossSpawnSystem>();
            root = bodies.GetSingletonEntity();
            Tick<BossMotionSystem>();
        }

        private void SetPhase(float phase)
        {
            var body = manager.GetComponentData<BossBody>(root);
            body.Phase = phase;
            manager.SetComponentData(root, body);
            Tick<BossMotionSystem>();
        }

        private Entity Part(BossRole role)
        {
            foreach (var joint in manager.GetBuffer<BossJoint>(root))
            {
                if (joint.Role == role && joint.Part != Entity.Null)
                {
                    return joint.Part;
                }
            }

            Assert.Fail("Missing " + role);
            return Entity.Null;
        }

        private int HealthOf(Entity target)
        {
            return manager.GetComponentData<Health>(target).Value;
        }

        private void Shoot(Entity target, int damage)
        {
            ShootAt(manager.GetComponentData<LocalTransform>(target), damage);
        }

        private void ShootAt(LocalTransform pose, int damage)
        {
            var bullet = manager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
            manager.SetComponentData(bullet, pose);
            manager.SetComponentData(bullet, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(bullet, new ContactDamage { Value = damage });
            manager.SetComponentEnabled<Dead>(bullet, false);
            Tick<CollisionSystem>();
            Assert.That(manager.IsComponentEnabled<Dead>(bullet), Is.True);
            Tick<BossVictorySystem>();
            Tick<BossSwarmSystem>();
            Tick<DropSystem>();
            Tick<DeathSystem>();
            commands.Update();
        }

        private void Tick<T>() where T : unmanaged, ISystem
        {
            world.GetOrCreateSystem<T>().Update(world.Unmanaged);
            manager.CompleteAllTrackedJobs();
        }
    }
}
