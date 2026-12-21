using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Presentation.Audio;
using BachAta.Rendering;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [TestCase(19, 2)]
        [TestCase(20, 1)]
        [TestCase(23, 2)]
        [TestCase(26, 1)]
        [TestCase(39, 1)]
        [TestCase(37, 2)]
        public void DisablingTheSwarmRestoresGunsWithoutChangingTheDismantlingGoal(int seed, int count)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            using var pods = manager.CreateEntityQuery(typeof(BossBrood));
            var settings = config.GetSingleton<BossSettings>();
            settings.FirstSeed = (uint)seed;
            settings.Swarm.PairChance = 1f;
            config.SetSingleton(settings);
            Start(BossGoal.Dismantle);
            var mounted = parts.CalculateEntityCount();
            var armed = guns.CalculateEntityCount();
            Assert.That(pods.CalculateEntityCount(), Is.EqualTo(count));

            settings.Swarm.Limit = 0;
            config.SetSingleton(settings);
            Start(BossGoal.Dismantle);
            Assert.That(pods.IsEmptyIgnoreFilter, Is.True);
            Assert.That(guns.CalculateEntityCount(), Is.EqualTo(armed + count));
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(mounted));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(mounted));
        }

        [Test]
        public void EachPodOwnsOneBeatAndLosingItOnlyClearsItsOwnMinions()
        {
            Hatch(BossGoal.Dismantle, 23);
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var pods = manager.CreateEntityQuery(typeof(BossBrood));
            Assert.That(pods.CalculateEntityCount(), Is.EqualTo(2));
            var first = Part(BossRole.Brood);
            var count = EnemySpawnerAuthoring.DefaultBoss.Swarm.Count;
            Assert.That(ChildrenOf(swarm, first), Is.EqualTo(count));
            Fly(120);
            Assert.That(swarm.CalculateEntityCount(), Is.EqualTo(2 * count));
            var before = manager.GetComponentData<GameState>(game).BossRemaining;
            OnBeat(first);
            Shoot(first, HealthOf(first));
            Assert.That(manager.Exists(first), Is.False);
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(before - 1));
            var second = pods.GetSingletonEntity();
            Assert.That(ChildrenOf(swarm, first), Is.Zero);
            Assert.That(ChildrenOf(swarm, second), Is.EqualTo(count));
            Fly(250);
            Assert.That(swarm.CalculateEntityCount(), Is.EqualTo(count), "the first pod's beat stays silent");
            Fly(40);
            Assert.That(ChildrenOf(swarm, second), Is.EqualTo(2 * count));
            Fly(90);
            Shoot(second, HealthOf(second));
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void SimultaneousHatchesShareSlotsBeforePlaybackAndVictoryClearsBoth()
        {
            Hatch(BossGoal.Core, 19);
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var pods = manager.CreateEntityQuery(typeof(BossBrood));
            using var pair = pods.ToEntityArray(Allocator.Temp);
            Assert.That(pair.Length, Is.EqualTo(2));
            OnBeat(pair[0]);
            OnBeat(pair[1]);
            Fly(1);
            Assert.That(swarm.CalculateEntityCount(), Is.EqualTo(EnemySpawnerAuthoring.DefaultBoss.Swarm.Limit));
            Assert.That(ChildrenOf(swarm, pair[0]), Is.Positive);
            Assert.That(ChildrenOf(swarm, pair[1]), Is.Positive);
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1000);
            Assert.That(swarm.IsEmptyIgnoreFilter && pods.IsEmptyIgnoreFilter, Is.True);
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void AFullFlockComesFromOnePodAndTracksTheShipWithoutFiring(BossGoal goal)
        {
            var ship = Hatch(goal);
            var pod = Part(BossRole.Brood);
            using var pods = manager.CreateEntityQuery(typeof(BossBrood));
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            Assert.That(pods.GetSingletonEntity(), Is.EqualTo(pod));
            Assert.That(manager.HasComponent<Emitter>(pod), Is.False);
            Assert.That(HealthOf(pod), Is.EqualTo(settings.Brood.Health));
            Assert.That(swarm.CalculateEntityCount(), Is.EqualTo(settings.Swarm.Count));
            var objective = manager.GetComponentData<GameState>(game).BossRemaining;
            var start = Position(pod);
            var target = Position(ship);
            using var first = swarm.ToEntityArray(Allocator.Temp);
            foreach (var child in first)
            {
                Assert.That(math.distance(Position(child), start), Is.LessThan(0.35f));
                Assert.That(manager.HasComponent<EnemyTag>(child), Is.True);
                Assert.That(manager.HasComponent<BossPart>(child) || manager.HasComponent<Emitter>(child), Is.False);
                Assert.That(manager.GetComponentData<ScoreValue>(child).Value, Is.EqualTo(settings.Swarm.Score));
            }

            Fly(100);
            Assert.That(swarm.CalculateEntityCount(), Is.EqualTo(2 * settings.Swarm.Count));
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(objective));
            foreach (var child in first)
            {
                Assert.That(math.distance(Position(child), target), Is.LessThan(math.distance(start, target) - 1f));
            }

            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(4f, 4f, 0f)));
            Fly(50);
            foreach (var child in first)
            {
                Assert.That(manager.GetComponentData<Velocity>(child).Value.x, Is.Positive);
            }
        }

        [Test]
        public void ShootingThePodOnABeatAlsoRemovesThePreviousBrood()
        {
            Hatch(BossGoal.Dismantle);
            var pod = Part(BossRole.Brood);
            var before = parts.CalculateEntityCount();
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            // Let the young clear the muzzle so none can intercept the test shot.
            Fly(120);
            Assert.That(swarm.CalculateEntityCount(), Is.Positive);
            OnBeat(pod);
            Shoot(pod, HealthOf(pod));
            Assert.That(manager.Exists(pod), Is.False);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            Assert.That(manager.GetComponentData<GameState>(game).BossRemaining, Is.EqualTo(before - 1));
            Fly(45);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void AShockwaveClearsMinionsWithoutReturningThemToTheRound()
        {
            Hatch(BossGoal.Core);
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            var pod = Part(BossRole.Brood);
            var spawner = manager.CreateSingleton(new EnemySpawner { SpawnedThisRound = 7 });
            manager.CreateSingleton(Shockwave.At(Position(pod)));
            manager.CreateSingleton(new ShockwaveSettings { Speed = 60f, MaxRadius = 24f });
            Tick<ShockwaveSystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            Assert.That(manager.GetComponentData<EnemySpawner>(spawner).SpawnedThisRound, Is.EqualTo(7));
            Assert.That(manager.GetComponentData<GameState>(game).WaveKills, Is.EqualTo(EnemySpawnerAuthoring.DefaultBoss.Swarm.Count));
            Assert.That(manager.Exists(pod), Is.True);
        }

        [Test]
        public void MinionKillsDropHeartsDuringCombatAndShareTheBoardCap()
        {
            HatchWithHearts();
            manager.SetComponentData(game, new WinRules { MaxPickups = 1, PowerDropCooldown = 20f });
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var children = swarm.ToEntityArray(Allocator.Temp);
            var position = new float3(3f, -1f, 0f);
            manager.SetComponentData(children[0], LocalTransform.FromPosition(position));
            Shoot(children[0], 1);
            using var pickups = manager.CreateEntityQuery(typeof(Pickup));
            var heart = pickups.GetSingletonEntity();
            Assert.That(manager.GetComponentData<Pickup>(heart).Kind, Is.EqualTo(PickupKind.Health));
            Assert.That(manager.GetComponentData<LocalTransform>(heart).Position, Is.EqualTo(position));
            Assert.That(manager.HasComponent<BossReward>(heart), Is.False);
            Assert.That(ReadRun().BossRemaining, Is.Positive);

            manager.SetComponentData(children[1], LocalTransform.FromPosition(-position));
            Shoot(children[1], 1);
            Assert.That(manager.Exists(children[1]), Is.False);
            Assert.That(pickups.GetSingletonEntity(), Is.EqualTo(heart));
            Assert.That(ReadRun().NextPowerDropAt, Is.Zero);
        }

        [Test]
        public void ExpiringMinionsAndThoseClearedWithTheirPodLeaveNoHearts()
        {
            HatchWithHearts();
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var children = swarm.ToEntityArray(Allocator.Temp);
            var minion = manager.GetComponentData<Minion>(children[0]);
            minion.Remaining = 0f;
            manager.SetComponentData(children[0], minion);
            Tick<BossSwarmSystem>();
            Tick<DropSystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(manager.Exists(children[0]), Is.False);
            Assert.That(swarm.CalculateEntityCount(), Is.Positive);
            Fly(100);
            Shoot(minion.Pod, HealthOf(minion.Pod));
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            using var pickups = manager.CreateEntityQuery(typeof(Pickup));
            Assert.That(pickups.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void MinionsScoreOnceOnShotOrRamAndNeverAdvanceDismantling()
        {
            var ship = Hatch(BossGoal.Dismantle);
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var children = swarm.ToEntityArray(Allocator.Temp);
            manager.SetComponentData(children[0], LocalTransform.FromPosition(new float3(3f, -1f, 0f)));
            Shoot(children[0], 1);
            Assert.That(manager.Exists(children[0]), Is.False);
            manager.SetComponentData(children[1], manager.GetComponentData<LocalTransform>(ship));
            Tick<CollisionSystem>();
            Tick<BossVictorySystem>();
            Tick<DeathSystem>();
            commands.Update();
            Assert.That(manager.Exists(children[1]), Is.False);
            Assert.That(HealthOf(ship), Is.EqualTo(2));
            var state = manager.GetComponentData<GameState>(game);
            Assert.That(state.Score, Is.EqualTo(2 * EnemySpawnerAuthoring.DefaultBoss.Swarm.Score));
            Assert.That(state.Kills, Is.EqualTo(2));
            Assert.That(state.BossRemaining, Is.EqualTo(parts.CalculateEntityCount()));
        }

        [Test]
        public void MinionHitPaysOncePopsPushesTheGridAndPrintsItsRotatedOutline()
        {
            Hatch(BossGoal.Core);
            var effects = manager.CreateEntity(typeof(ScreenShake));
            manager.AddBuffer<ScorePopup>(effects);
            manager.AddBuffer<ScarLoop>(effects);
            manager.AddBuffer<ExplosionEvent>(effects);
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            var pod = Part(BossRole.Brood);
            manager.AddComponentData(pod, new Explosion { SparkPrefab = game, HitSparkCount = 5, HitSparkSpeed = 4 });
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using var children = swarm.ToEntityArray(Allocator.Temp);
            var child = children[0];
            var pos = new float2(2.75f, -3.25f);
            manager.SetComponentData(child, LocalTransform.FromPosition(new float3(pos, 0f)));
            manager.SetComponentData(child, new Velocity { Value = new float2(0, 1) });
            var field = AddGrid(0);
            var grid = manager.GetComponentData<Grid>(field);
            grid.ExplosionRadius = 1.5f;
            grid.ExplosionKickPerTrauma = 90f;
            grid.BulletStrength = 32f;
            manager.SetComponentData(field, grid);
            Tick<GridSystem>();
            var nearest = Nearest(field, pos);
            var wake = math.length(manager.GetBuffer<GridDisplacement>(field)[nearest].Value);
            Assert.That(wake, Is.InRange(.00001f, .01f));
            Shoot(child, 1);
            Assert.That(ReadRun().Score, Is.EqualTo(50));
            Assert.That(ReadRun().Kills, Is.EqualTo(1));
            var popup = manager.GetBuffer<ScorePopup>(effects)[0];
            Assert.That(popup.Value, Is.EqualTo(50));
            Assert.That(CueRules.ForPopup(popup.Kind), Is.EqualTo(SoundCue.MinionPop));
            var events = manager.GetBuffer<ExplosionEvent>(effects);
            Assert.That(events.Length, Is.EqualTo(1));
            Assert.That(events[0].Position, Is.EqualTo(pos));
            Assert.That(events[0].Explosion.Trauma, Is.InRange(.01f, .1f));
            Tick<GridSystem>();
            Assert.That(math.length(manager.GetBuffer<GridDisplacement>(field)[nearest].Value), Is.GreaterThan(5f * wake));
            var loops = manager.GetBuffer<ScarLoop>(effects);
            Assert.That(loops.Length, Is.EqualTo(1));
            Assert.That(loops[0].Tint, Is.EqualTo(settings.Brood.Tint));
            var shape = new BossOutline(bodies.GetSingleton<BossBody>().Seed, settings.Brood).Offspring();
            foreach (var point in loops[0].Points)
            {
                var local = math.mul(float2x2.Rotate(-math.PI / 2), point - pos) / settings.Swarm.Radius;
                Assert.That(shape.Distance(local), Is.Zero.Within(.00002f));
            }

            Fly(100);
            Shoot(pod, HealthOf(pod));
            Assert.That(ReadRun().Score, Is.EqualTo(50 + settings.Brood.Health * settings.ScorePerHealth));
            Assert.That(ReadRun().Kills, Is.EqualTo(2), "orphans do not score");
        }

        [Test]
        public void MinionsExpireAndNeverSurviveAVictoryQuitOrRetry()
        {
            Hatch(BossGoal.Core);
            using var swarm = manager.CreateEntityQuery(typeof(Minion));
            using (var children = swarm.ToEntityArray(Allocator.Temp))
            {
                foreach (var child in children)
                {
                    var minion = manager.GetComponentData<Minion>(child);
                    minion.Remaining = 0f;
                    manager.SetComponentData(child, minion);
                }
            }

            Fly(1);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            Assert.That(ReadRun().Score + ReadRun().Kills, Is.Zero);
            Fly(45);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.False);
            Start(BossGoal.Core);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            Fly(1);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.False);
            SetPhase(0.85f);
            Shoot(Part(BossRole.Core), 1000);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
            Start(BossGoal.Core);
            Fly(1);
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.False);
            manager.CreateEntity(typeof(QuitRequest));
            Tick<QuitSystem>();
            Assert.That(swarm.IsEmptyIgnoreFilter, Is.True);
        }

        private int ChildrenOf(EntityQuery swarm, Entity pod)
        {
            using var children = swarm.ToComponentDataArray<Minion>(Allocator.Temp);
            var count = 0;
            foreach (var child in children)
            {
                count += child.Pod == pod ? 1 : 0;
            }

            return count;
        }

        private void OnBeat(Entity pod)
        {
            var brood = manager.GetComponentData<BossBrood>(pod);
            brood.Timer = 0f;
            manager.SetComponentData(pod, brood);
        }

        private void HatchWithHearts()
        {
            PrepareRewards();
            using var query = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = query.GetSingleton<BossSettings>();
            settings.Swarm.HealthChance = 1f;
            query.SetSingleton(settings);
            Hatch(BossGoal.Core);
        }

        private Entity Hatch(BossGoal goal, uint seed = 20)
        {
            using var query = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = query.GetSingleton<BossSettings>();
            settings.FirstSeed = seed;
            settings.Swarm.PairChance = 1f;
            settings.Swarm.FirstBeat = 0f;
            settings.Arms.FirstMove = 20f;
            query.SetSingleton(settings);
            Start(goal);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0f, -6f, 0f)));
            manager.SetComponentData(ship, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(ship, new Health { Value = 3, Max = 3 });
            Fly(1);
            return ship;
        }

        private float2 Position(Entity entity)
        {
            return manager.GetComponentData<LocalTransform>(entity).Position.xy;
        }

        private void Fly(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                Tick<BossMotionSystem>();
                Tick<MovementSystem>();
                Tick<BossVictorySystem>();
                Tick<BossSwarmSystem>();
                Tick<DeathSystem>();
                commands.Update();
            }
        }
    }
}
