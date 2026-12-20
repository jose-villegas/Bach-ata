using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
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
    internal class BossEncounterTests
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

        [Test]
        public void ProjectorsExtendTheWindowAndCoreKillShutsDownEverything()
        {
            Start(BossGoal.Core);
            var core = Part(BossRole.Core);
            var hp = HealthOf(core);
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

        [Test]
        public void DismantleStopsIndividualGunsAndDrivesAndNeedsTheLastTarget()
        {
            Start(BossGoal.Dismantle);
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

        [Test]
        public void CoreCanBeRushedAndPracticeIgnoresRegularWinConditions()
        {
            Start(BossGoal.Core);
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
        public void ConfiguredSeedSelectsTheFamilyAndRetryReturnsThereAfterContinuing()
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.FirstSeed = uint.MaxValue - 1;
            settings.Core.Health = 0;
            config.SetSingleton(settings);
            Start(BossGoal.Core);
            Assert.That(bodies.GetSingleton<BossBody>().Family, Is.EqualTo(BossFamily.Spine));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(1));
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1);
            manager.CreateEntity(typeof(ContinueRequest));
            Tick<ContinueSystem>();
            Tick<BossSpawnSystem>();
            Assert.That(bodies.GetSingleton<BossBody>().Family, Is.EqualTo(BossFamily.Pincer));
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

        private void Start(BossGoal goal)
        {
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
            var bullet = manager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform), typeof(CircleCollider), typeof(ContactDamage), typeof(Dead));
            manager.SetComponentData(bullet, manager.GetComponentData<LocalTransform>(target));
            manager.SetComponentData(bullet, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(bullet, new ContactDamage { Value = damage });
            manager.SetComponentEnabled<Dead>(bullet, false);
            Tick<CollisionSystem>();
            Assert.That(manager.IsComponentEnabled<Dead>(bullet), Is.True);
            Tick<BossVictorySystem>();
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
