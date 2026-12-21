using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Worms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Worms
{
    internal class WormSystemTests
    {
        private const float Step = 1f / 60f;
        private static readonly float2 Bounds = new(2.5f, 6f);

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private EndFixedStepSimulationEntityCommandBufferSystem commands;
        private Entity spawner;
        private Entity effects;
        private WormSettings settings;
        private float time;
        private BlobAssetReference<ScarShape> scarShape;

        [SetUp]
        public void SetUp()
        {
            world = new World("WormSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<WormSystem>();
            commands = world.CreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
            time = 0f;

            entityManager.CreateSingleton(new GameState { RoundsCleared = 1 });
            entityManager.CreateSingleton(new Playfield { HalfExtents = Bounds + 2f });
            effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
            entityManager.AddBuffer<ScarMark>(effects);
            var builder = new BlobBuilder(Allocator.Temp);
            ref var shape = ref builder.ConstructRoot<ScarShape>();
            builder.Allocate(ref shape.Segments, 1)[0] = new float4(-0.4f, 0f, 0.4f, 0f);
            scarShape = builder.CreateBlobAssetReference<ScarShape>(Allocator.Persistent);
            builder.Dispose();

            settings = new WormSettings
            {
                LoopPrefab = Link(), BarPrefab = Link(),
                WaveDuration = 1000f, WaveBreak = 20f, FirstInterval = 20f, LastInterval = 20f, WithdrawSpeed = 8f, FirstWorms = 3, LastWorms = 3, FirstRound = 1,
                HoleRadius = 2f, Depth = -0.99f, Twist = math.radians(90f), OpenTime = 1.5f,
                Separation = 5f, PlayerClearance = 3f,
                Speed = 1.4f, WeaveAmplitude = math.radians(40f), WeaveFrequency = 2f * math.PI * 0.5f, TurnRate = math.radians(120f),
                MaxLinks = 400, RimFraction = 0.8f, Turns = 1f, LinkStep = math.radians(12f), LinkScale = 0.55f, LinkRadius = 0.2f, HideLead = 1f, HideTime = 0.2f,
                EmergeRate = math.radians(220f), Spin = math.radians(60f),
                Health = 30, Score = 2500, BurstInterval = 0.05f, ReleaseStiffness = 40f, ReleaseDamping = 0.3f,
            };
            spawner = entityManager.CreateEntity(typeof(WormSettings), typeof(WormSpawner));
            entityManager.SetComponentData(spawner, settings);
            entityManager.SetComponentData(spawner, new WormSpawner { Timer = 0f, Random = Random.CreateFromIndex(3) });
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            scarShape.Dispose();
        }

        [Test]
        public void BossWarningWithdrawsLiveWormsWithoutGrowingReplacingOrFreezingThem()
        {
            Tick(180);
            var hole = Holes()[0];
            var before = entityManager.GetComponentData<WormHole>(hole);
            Assert.That(LiveLinks().Length, Is.Positive);
            var clock = entityManager.GetComponentData<WormSpawner>(spawner);
            using var games = entityManager.CreateEntityQuery(typeof(GameState));
            games.SetSingleton(new GameState { Stage = EnemySpawnerAuthoring.DefaultStages.Next(4) });
            Tick(2);
            var after = entityManager.GetComponentData<WormHole>(hole);
            Assert.That(after.Phase, Is.EqualTo(WormPhase.Withdrawing));
            Assert.That(after.Emerged, Is.LessThan(before.Emerged));
            Assert.That(after.Links, Is.EqualTo(before.Links));
            Assert.That(LiveLinks().Length, Is.Positive);
            entityManager.CreateSingleton(new BossBody());
            Tick(600);
            Assert.That(Holes().Length, Is.Zero);
            Assert.That(LiveLinks().Length, Is.Zero);
            Assert.That(entityManager.GetComponentData<WormSpawner>(spawner), Is.EqualTo(clock));
        }

        [Test]
        public void Update_BeforeTheFirstRound_OpensNoHole()
        {
            entityManager.CreateEntityQuery(typeof(GameState)).SetSingleton(new GameState { RoundsCleared = 0 });

            Tick(600);

            Assert.That(Holes().Length, Is.EqualTo(0));
        }

        [Test]
        public void Update_OversizedOpening_KeepsBothDiamondsInsideTheField()
        {
            settings.Loom = new LoomSettings
            {
                Passes = 1, Warning = 1f, Sweep = 3f, CoreRadius = 0.4f, GapWidth = 12f, Health = 15
            };
            entityManager.SetComponentData(spawner, settings);
            entityManager.SetComponentData(spawner, new WormSpawner { LoomTurn = true, Random = Random.CreateFromIndex(43) });
            Tick(1);
            using var folds = entityManager.CreateEntityQuery(typeof(LoomFold));
            using var pair = folds.ToComponentDataArray<LoomFold>(Allocator.Temp);
            Assert.That(pair.Length, Is.EqualTo(2));
            foreach (var fold in pair)
            {
                Assert.That(fold.Side * fold.Centre.x + fold.Settings.CoreRadius, Is.EqualTo(4.5f).Within(1e-5f));
                Assert.That(fold.Width, Is.EqualTo(2f * fold.Settings.CoreRadius).Within(1e-5f));
            }
        }

        [Test]
        public void Update_ShockwaveClearsLoomAndSkipsTheNextPassWithoutShorteningTheThird()
        {
            settings.Loom = new LoomSettings
            {
                Passes = 3, Warning = 0.3f, Sweep = 0.6f, Recovery = 0.1f, StartInset = 3.5f,
                CoreRadius = 0.58f, GapWidth = 2f, Health = 30
            };
            entityManager.SetComponentData(spawner, settings);
            entityManager.SetComponentData(spawner, new WormSpawner { LoomTurn = true, Random = Random.CreateFromIndex(43) });
            var sweep = world.CreateSystem<LoomSystem>();
            using var folds = entityManager.CreateEntityQuery(typeof(LoomFold));
            Tick(1);
            entityManager.AddComponentData(effects, Shockwave.At(float2.zero));
            sweep.Update(world.Unmanaged);
            using var cores = folds.ToEntityArray(Allocator.Temp);
            Assert.That(cores.Length, Is.EqualTo(2));
            foreach (var core in cores)
            {
                Assert.That(entityManager.IsComponentEnabled<Dead>(core), Is.True);
            }

            entityManager.DestroyEntity(folds);
            Tick(65);
            Assert.That(entityManager.GetComponentData<WormSpawner>(spawner).LoomPass, Is.EqualTo(2));
            entityManager.SetComponentData(effects, default(Shockwave));
            Tick(50);
            Assert.That(folds.IsEmptyIgnoreFilter, Is.True);
            Tick(6);
            using var next = folds.ToComponentDataArray<LoomFold>(Allocator.Temp);
            Assert.That(next.Length, Is.EqualTo(2));
            foreach (var fold in next)
            {
                Assert.That(fold.Age, Is.Zero);
                Assert.That(fold.Moving, Is.False);
            }
        }

        [Test]
        public void Update_DiamondHitboxGrowsWithTheSpriteAfterTheWarp()
        {
            var sweep = world.CreateSystem<LoomSystem>();
            var fold = new LoomFold
            {
                Side = 1f, Width = 4f, Speed = 3f,
                Settings = new LoomSettings
                {
                    WarpSeconds = 0.3f, GrowSeconds = 0.25f, WeaveSeconds = 0.65f,
                    Warning = 1.35f, Sweep = 3.9f, CoreRadius = 0.4f
                }
            };
            using var buffer = new EntityCommandBuffer(Allocator.Temp);
            fold.Spawn(buffer, Entity.Null);
            buffer.Playback(entityManager);
            using var folds = entityManager.CreateEntityQuery(typeof(LoomFold));
            var diamond = folds.GetSingletonEntity();
            Assert.That(entityManager.GetComponentData<LocalTransform>(diamond).Scale, Is.Zero);
            Assert.That(entityManager.GetComponentData<CircleCollider>(diamond).Radius, Is.Zero);
            world.SetTime(new TimeData(0.425f, 0.425f));
            sweep.Update(world.Unmanaged);
            Assert.That(entityManager.GetComponentData<CircleCollider>(diamond).Radius, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(entityManager.GetComponentData<LocalTransform>(diamond).Scale, Is.EqualTo(0.2f * 64f / 22f).Within(1e-5f));
            Assert.That(folds.GetSingleton<LoomFold>().VisibleLength, Is.Zero);
            world.SetTime(new TimeData(1.4f, 0.975f));
            sweep.Update(world.Unmanaged);
            Assert.That(entityManager.GetComponentData<CircleCollider>(diamond).Radius, Is.EqualTo(0.4f));
            Assert.That(entityManager.GetComponentData<LocalTransform>(diamond).Position.y, Is.EqualTo(-0.15f).Within(1e-5f));
        }

        [TestCase(-1f, 0.5f)]
        [TestCase(1f, 0.5f)]
        [TestCase(-1f, 2f)]
        [TestCase(1f, 2f)]
        public void Update_BrokenThread_DissolvesOutwardAfterDiamondIsGone(float side, float age)
        {
            var dissolve = world.CreateSystem<LoomDissolveSystem>();
            var death = world.CreateSystem<DeathSystem>();
            var diamond = entityManager.CreateEntity(typeof(LoomFold), typeof(Dead));
            entityManager.SetComponentData(diamond, new LoomFold
            {
                Centre = new float2(side, 3f), Side = side, Width = 4f, Age = age,
                Settings = new LoomSettings { Warning = 1f, WeaveSeconds = 1f, Sweep = 3f, CoreRadius = 0.5f, DissolveSeconds = 0.4f }
            });
            using var threads = entityManager.CreateEntityQuery(typeof(LoomDissolve));
            world.SetTime(new TimeData(0, 0.2f));
            dissolve.Update(world.Unmanaged);
            death.Update(world.Unmanaged);
            commands.Update();

            Assert.That(entityManager.Exists(diamond), Is.False);
            var thread = threads.GetSingleton<LoomDissolve>();
            Assert.That(thread.Fold.ThreadX(thread.Cleared), Is.EqualTo(side * 1.5f));
            Assert.That(entityManager.HasComponent<LoomFold>(threads.GetSingletonEntity()), Is.False);
            Assert.That(entityManager.HasComponent<EnemyTag>(threads.GetSingletonEntity()), Is.False);

            dissolve.Update(world.Unmanaged);
            commands.Update();
            thread = threads.GetSingleton<LoomDissolve>();
            Assert.That(thread.Fold.ThreadX(thread.Cleared), Is.EqualTo(side * (age < 1f ? 2.25f : 3f)));
            Assert.That(thread.Fold.ThreadX(thread.Fold.VisibleLength), Is.EqualTo(side * (age < 1f ? 3f : 4.5f)));
            Assert.That(thread.Fold.Age, Is.EqualTo(age), "a broken warning must never turn solid");
            Assert.That(thread.Fold.Centre.y, Is.EqualTo(3f));

            dissolve.Update(world.Unmanaged);
            commands.Update();
            Assert.That(threads.IsEmptyIgnoreFilter, Is.True);
        }

        [TestCase(true, 2f)]
        [TestCase(false, 4f)]
        public void Update_SpentOrExpiredThread_StaysGone(bool spent, float age)
        {
            var dissolve = world.CreateSystem<LoomDissolveSystem>();
            var diamond = entityManager.CreateEntity(typeof(LoomFold), typeof(Dead));
            entityManager.SetComponentData(diamond, new LoomFold
            {
                Spent = spent, Width = 4f, Age = age,
                Settings = new LoomSettings { Warning = 1f, Sweep = 3f, CoreRadius = 0.5f, DissolveSeconds = 0.4f }
            });
            dissolve.Update(world.Unmanaged);
            commands.Update();
            using var threads = entityManager.CreateEntityQuery(typeof(LoomDissolve));
            Assert.That(threads.IsEmptyIgnoreFilter, Is.True);
        }

        [Test]
        public void Update_LoomWaitsForTurretThenRunsFivePassesAndReturnsToWorms()
        {
            settings.WaveDuration = 30f;
            settings.Loom = new LoomSettings
            {
                Passes = 5, Warning = 1.35f, Sweep = 3.9f, Recovery = 0.15f, GapWidth = 2f, StartInset = 3.5f,
                Health = 25, CoreRadius = 0.4f, TurretPauseLead = 4f
            };
            entityManager.SetComponentData(spawner, settings);
            entityManager.SetComponentData(spawner, new WormSpawner { Cycle = 49.9f, Random = Random.CreateFromIndex(43) });
            var turret = entityManager.CreateEntity(typeof(TurretTag));
            using var folds = entityManager.CreateEntityQuery(typeof(LoomFold));
            Tick(60);
            Assert.That(folds.IsEmptyIgnoreFilter, Is.True);
            Assert.That(entityManager.GetComponentData<WormSpawner>(spawner).Cycle, Is.Zero);
            entityManager.DestroyEntity(turret);

            var side = 1f;
            for (var pass = 0; pass < settings.Loom.Passes; pass++)
            {
                Tick(2);
                using var pair = folds.ToComponentDataArray<LoomFold>(Allocator.Temp);
                Assert.That(pair.Length, Is.EqualTo(2));
                var left = pair[pair[0].Side < 0 ? 0 : 1];
                var right = pair[pair[0].Side < 0 ? 1 : 0];
                Assert.That(left.Side, Is.EqualTo(-1f));
                Assert.That(right.Side, Is.EqualTo(1f));
                Assert.That((left.Centre.x + right.Centre.x) * side, Is.Positive);
                Assert.That(right.Centre.x - left.Centre.x - 2f * settings.Loom.CoreRadius, Is.EqualTo(settings.Loom.GapWidth).Within(1e-5f));
                Assert.That(left.Width + right.Width + settings.Loom.GapWidth, Is.EqualTo(9f).Within(1e-5f));
                Assert.That(Holes().Length, Is.Zero);
                entityManager.DestroyEntity(folds);
                Tick(321);
                Assert.That(folds.IsEmptyIgnoreFilter, Is.True, "a broken core stays gone until the next pass");
                side = -side;
                Tick(1);
            }

            Tick(1198);
            Assert.That(Holes().Length, Is.Zero);
            Tick(5);
            Assert.That(Holes().Length, Is.Positive);
            Assert.That(folds.IsEmptyIgnoreFilter, Is.True);
        }

        [TestCase(-0.25f)]
        [TestCase(49.75f)]
        public void Update_WaveWaitsForLastGunship_ThenGetsItsFullDuration(float cycle)
        {
            settings.WaveDuration = 30f;
            entityManager.SetComponentData(spawner, settings);
            entityManager.SetComponentData(spawner, new WormSpawner { Cycle = cycle, Random = Random.CreateFromIndex(3) });
            var first = entityManager.CreateEntity(typeof(GunshipTag));
            var last = entityManager.CreateEntity(typeof(GunshipTag));

            Tick(60);
            entityManager.DestroyEntity(first);
            Tick(60);
            Assert.That(Holes().Length, Is.Zero);
            Assert.That(entityManager.GetComponentData<WormSpawner>(spawner).Cycle, Is.Zero);

            entityManager.DestroyEntity(last);
            Tick(1);
            Assert.That(Holes().Length, Is.EqualTo(1));
            Assert.That(entityManager.GetComponentData<WormSpawner>(spawner).Cycle, Is.EqualTo(Step).Within(1e-5f));
            Tick(30 * 60 - 2);
            Assert.That(Alive(), Is.Positive);
            Tick(2);
            Assert.That(Alive(), Is.Zero);
        }

        [Test]
        public void Update_TimerRunsOut_OpensAHoleWithItsWormPointingAtIt()
        {
            Tick(2);

            var holes = Holes();
            Assert.That(holes.Length, Is.EqualTo(1));
            var links = Links();
            Assert.That(links.Length, Is.GreaterThan(0), "the head waits in the centre");
            for (var i = 0; i < links.Length; i++)
            {
                var link = entityManager.GetComponentData<WormLink>(links[i]);
                Assert.That(link.Hole, Is.EqualTo(holes[0]));
                Assert.That(entityManager.GetComponentData<HealthOwner>(links[i]).Value, Is.EqualTo(holes[0]));
            }

            Assert.That(entityManager.GetComponentData<Health>(holes[0]).Value, Is.EqualTo(settings.Health));
        }

        [Test]
        public void Update_Opening_EasesDown_ThenTheWormSpiralsOutSmallToFull()
        {
            Tick(1);
            var hole = Holes()[0];
            var previous = 0f;
            var headWasSmall = false;
            var end = WormMath.SpiralEnd(settings.Turns);
            for (var i = 0; i < 600 && entityManager.GetComponentData<WormHole>(hole).Emerged < end; i++)
            {
                Tick(1);
                var strength = entityManager.GetComponentData<GridHole>(hole).Strength;
                Assert.That(previous - strength, Is.LessThan(0.03f), $"a jump at step {i}");
                previous = strength;
                var head = Head();
                headWasSmall |= head.Scale > 0f && head.Scale < settings.LinkScale * 0.5f;
            }

            Assert.That(headWasSmall, Is.True, "the head came out small");
            Assert.That(Head().Scale, Is.EqualTo(settings.LinkScale).Within(1e-4f), "and reached full size at the rim");
            var centre = entityManager.GetComponentData<GridHole>(hole).Position;
            Assert.That(math.distance(Head().Position.xy, centre), Is.EqualTo(settings.HoleRadius * settings.RimFraction).Within(settings.Speed * Step), "at the rim, or its first step past it");
            Assert.That(Tail().Scale, Is.LessThan(Head().Scale), "the tail is still on its way out of the hole");
            Tick(60);
            Assert.That(entityManager.GetComponentData<GridHole>(hole).Strength, Is.EqualTo(settings.Depth).Within(1e-4f), "full depth");
        }

        [Test]
        public void Update_PastTheRim_TheSpiralStops_AndTheWormCrawlsOff_StillGrowingOutOfTheHole()
        {
            Tick(1);
            var hole = Holes()[0];
            var centre = entityManager.GetComponentData<GridHole>(hole).Position;
            var end = WormMath.SpiralEnd(settings.Turns);
            while (entityManager.GetComponentData<WormHole>(hole).Emerged < end)
            {
                Tick(1);
            }

            var spin = entityManager.GetComponentData<WormHole>(hole).Spin;
            var linksAtTheRim = Links().Length;
            Tick(8 * 60);

            Assert.That(entityManager.GetComponentData<WormHole>(hole).Spin, Is.EqualTo(spin), "the spiral no longer turns");
            Assert.That(entityManager.GetComponentData<GridHole>(hole).Position, Is.EqualTo(centre), "the hole stays where it opened");
            using var links = Links();
            Assert.That(links.Length, Is.GreaterThan(linksAtTheRim + 20), "it keeps growing as it crawls");
            Assert.That(links.Length, Is.EqualTo(entityManager.GetComponentData<WormHole>(hole).Links));
            Assert.That(math.distance(Tail().Position.xy, centre), Is.LessThan(0.05f), "its tail is still down in the hole");
            Assert.That(Tail().Scale, Is.EqualTo(0f).Within(0.05f));
            Assert.That(Head().Scale, Is.EqualTo(settings.LinkScale).Within(1e-4f));
            Assert.That(math.distance(Head().Position.xy, centre), Is.GreaterThan(settings.HoleRadius), "while its head is out on the field");
            for (var i = 1; i < links.Length; i++)
            {
                var gap = math.distance(entityManager.GetComponentData<LocalTransform>(links[i]).Position, entityManager.GetComponentData<LocalTransform>(links[i - 1]).Position);
                Assert.That(gap, Is.LessThan(settings.HoleRadius * settings.RimFraction * settings.LinkStep * 1.05f), $"link {i} keeps up with the one ahead: one chain from the head to the hole");
            }
        }

        [Test]
        public void Update_AShockwaveComing_TheWormSinksAway_UnhurtAndOutOfReach_ThenComesBackFromNothing()
        {
            Tick(1);
            var hole = Holes()[0];
            Tick(8 * 60);
            var centre = entityManager.GetComponentData<GridHole>(hole).Position;
            var head = Head().Position.xy;
            var grown = entityManager.GetComponentData<WormHole>(hole).Links;
            var health = 12;
            entityManager.SetComponentData(hole, new Health { Value = health, Max = settings.Health });

            // A ring growing toward the worm from beyond its head, still far off.
            var origin = head + math.normalize(head - centre) * 30f;
            var wave = Shockwave.At(origin);
            wave.Radius = 10f;
            entityManager.AddComponentData(effects, wave);
            Tick(1);
            Assert.That(entityManager.GetComponentData<WormHole>(hole).Phase, Is.EqualTo(WormPhase.Open), "a ring far off is no reason to hide");

            wave.Radius = math.distance(head, origin) - settings.LinkRadius - settings.HideLead * 0.5f;
            entityManager.SetComponentData(effects, wave);
            Tick(1);
            Assert.That(entityManager.GetComponentData<WormHole>(hole).Phase, Is.EqualTo(WormPhase.Hiding), "the ring is close: it hides");

            Tick(6);
            Assert.That(Head().Scale, Is.InRange(0.2f * settings.LinkScale, 0.8f * settings.LinkScale), "its links sinking");
            Assert.That(entityManager.GetComponentData<CircleCollider>(Links()[0]).Radius, Is.LessThan(0.8f * settings.LinkRadius), "and their hitboxes with them");

            var bursts = 0;
            for (var i = 0; i < 30; i++)
            {
                Tick(1);
                bursts += entityManager.GetBuffer<ExplosionEvent>(effects).Length;
            }

            var worm = entityManager.GetComponentData<WormHole>(hole);
            Assert.That(worm.Phase, Is.EqualTo(WormPhase.Hiding), "the ring hasn't passed the hole yet");
            Assert.That(LiveLinks().Length, Is.EqualTo(0), "gone: nothing to hit");
            Assert.That(worm.Links, Is.EqualTo(0));
            Assert.That(entityManager.GetBuffer<WormTrail>(hole).Length, Is.EqualTo(0), "nor a trail to come back along");
            Assert.That(bursts, Is.EqualTo(0), "it went without a burst");

            wave.Radius = math.distance(centre, origin) + settings.HoleRadius + 0.5f;
            entityManager.SetComponentData(effects, wave);
            Tick(1);
            Assert.That(entityManager.GetComponentData<WormHole>(hole).Phase, Is.EqualTo(WormPhase.Open), "the ring is past the hole: it comes back out");

            Tick(60);
            worm = entityManager.GetComponentData<WormHole>(hole);
            Assert.That(worm.Phase, Is.EqualTo(WormPhase.Open), "a passed ring cannot drive the worm back down");
            Assert.That(worm.Links, Is.GreaterThan(0).And.LessThan(grown / 2), "from nothing, growing again");
            Assert.That(LiveLinks().Length, Is.EqualTo(worm.Links));
            Assert.That(entityManager.GetComponentData<Health>(hole).Value, Is.EqualTo(health), "the damage it took stays");
        }

        [Test]
        public void Update_WhileAShockwaveRuns_NoHoleOpens()
        {
            settings.FirstInterval = settings.LastInterval = 0.5f;
            entityManager.SetComponentData(spawner, settings);
            var wave = Shockwave.At(new float2(0f, -20f));
            entityManager.AddComponentData(effects, wave);
            Tick(3 * 60);
            Assert.That(Holes().Length, Is.EqualTo(0), "a hole opened now would open in the ring's way");

            wave.Active = false;
            entityManager.SetComponentData(effects, wave);
            Tick(2 * 60);
            Assert.That(Holes().Length, Is.GreaterThan(0), "they open again once it's over");
        }

        [Test]
        public void Update_AtItsFullLength_TheWormStopsWhereItIs()
        {
            settings.MaxLinks = 60;
            settings.FirstInterval = settings.LastInterval = 1000f;
            entityManager.SetComponentData(spawner, settings);
            Tick(1);
            var hole = Holes()[0];
            Tick(60 * 60);
            var head = Head().Position;

            Tick(120);

            Assert.That(Links().Length, Is.EqualTo(60));
            Assert.That(Head().Position, Is.EqualTo(head), "it stays put rather than pull its tail out");
            Assert.That(math.distance(Tail().Position.xy, entityManager.GetComponentData<GridHole>(hole).Position), Is.LessThan(0.05f));
        }

        [Test]
        public void Update_ALongRun_AtMostThreeHoles_KeptApartAndOnTheField()
        {
            settings.FirstInterval = settings.LastInterval = 1f;
            entityManager.SetComponentData(spawner, settings);
            var most = 0;
            for (var i = 0; i < 60 * 60; i++)
            {
                Tick(1);
                using var holes = Holes();
                most = math.max(most, holes.Length);
                Assert.That(holes.Length, Is.LessThanOrEqualTo(3));
                for (var a = 0; a < holes.Length; a++)
                {
                    var position = entityManager.GetComponentData<GridHole>(holes[a]).Position;
                    Assert.That(math.all(math.abs(position) <= Bounds + 1e-4f), Is.True, $"{position} off the field");
                    for (var b = a + 1; b < holes.Length; b++)
                    {
                        var other = entityManager.GetComponentData<GridHole>(holes[b]).Position;
                        Assert.That(math.distance(position, other), Is.GreaterThan(settings.Separation - 0.05f), $"step {i}");
                    }
                }
            }

            Assert.That(most, Is.EqualTo(3));
        }

        [Test]
        public void Update_ALongCrawl_TheHeadStaysOnTheField()
        {
            Tick(2);
            var hole = Holes()[0];
            var field = Bounds + 2f;
            var travelled = 0f;
            var previous = Head().Position.xy;
            for (var i = 0; i < 60 * 60; i++)
            {
                Tick(1);
                var head = Head().Position.xy;
                Assert.That(math.all(math.abs(head) <= field + 1e-4f), Is.True, $"{head} off the field at step {i}");
                travelled += math.distance(head, previous);
                previous = head;
            }

            Assert.That(travelled, Is.GreaterThan(30f), "it kept crawling");
            Assert.That(entityManager.Exists(hole), Is.True);
        }

        [Test]
        public void Update_ShotDown_LinksBurstHeadFirst_ThenTheHoleSpringsUpAndCloses()
        {
            Tick(1);
            var hole = Holes()[0];
            Tick(4 * 60);
            entityManager.SetComponentData(hole, new Health { Value = 0, Max = settings.Health });

            Tick(1);
            Assert.That(entityManager.IsComponentEnabled<Dead>(Links()[0]), Is.True, "the head bursts first");
            Assert.That(entityManager.IsComponentEnabled<Dead>(Links()[Links().Length - 1]), Is.False, "the tail last");
            Assert.That(entityManager.GetBuffer<ExplosionEvent>(effects).Length, Is.GreaterThan(0));

            var highest = -1f;
            for (var i = 0; i < 10 * 60 && entityManager.Exists(hole); i++)
            {
                Tick(1);
                if (entityManager.Exists(hole))
                {
                    highest = math.max(highest, entityManager.GetComponentData<GridHole>(hole).Strength);
                }
            }

            foreach (var link in Links())
            {
                Assert.That(entityManager.IsComponentEnabled<Dead>(link), Is.True);
            }

            Assert.That(highest, Is.GreaterThan(0.2f), "the pinch let go into a bulge");
            Assert.That(entityManager.Exists(hole), Is.False, "then the hole closed");
        }

        [Test]
        public void Update_AWave_KeepsItsWormsAlive_MoreAsItGoesOn()
        {
            settings.WaveDuration = 20f;
            settings.FirstWorms = 2;
            settings.LastWorms = 4;
            settings.FirstInterval = settings.LastInterval = 0.5f;
            entityManager.SetComponentData(spawner, settings);

            Tick(3 * 60);
            Assert.That(Holes().Length, Is.EqualTo(2), "two as it starts");

            entityManager.SetComponentData(Holes()[0], new Health { Value = 0, Max = settings.Health });
            Tick(60);
            Assert.That(Alive(), Is.EqualTo(2), "one shot down is made up");

            Tick(15 * 60);
            Assert.That(Alive(), Is.EqualTo(4), "four by its end");
        }

        [Test]
        public void Update_ShotDown_LeavesAPickupWhereItsHoleWas()
        {
            var player = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform));
            entityManager.AddComponentData(player, new Health { Value = 5, Max = 10 });
            entityManager.SetComponentData(player, LocalTransform.FromPosition(new float3(0f, -100f, 0f)));
            settings.HealthPickup = Pickup(PickupKind.Health);
            settings.PowerPickup = Pickup(PickupKind.Power);
            entityManager.SetComponentData(spawner, settings);
            Tick(1);
            var hole = Holes()[0];
            Tick(60);
            entityManager.SetComponentData(hole, new Health { Value = 0, Max = settings.Health });

            Tick(1);
            var dropped = entityManager.CreateEntityQuery(typeof(Pickup)).ToEntityArray(Allocator.Temp);
            Assert.That(dropped.Length, Is.EqualTo(1));
            var at = entityManager.GetComponentData<LocalTransform>(dropped[0]).Position.xy;
            Assert.That(math.distance(at, entityManager.GetComponentData<GridHole>(hole).Position), Is.LessThan(1e-4f));

            Tick(60);
            Assert.That(entityManager.CreateEntityQuery(typeof(Pickup)).CalculateEntityCount(), Is.EqualTo(1), "one, not one a step");
        }

        [TestCase(1, false)]
        [TestCase(3, true)]
        public void WormAndEnemy_SharePickupSlotsAndPowerCooldown(int cap, bool power)
        {
            var drops = world.CreateSystem<DropSystem>();
            entityManager.CreateSingleton(new WinRules { MaxPickups = cap, PowerDropCooldown = 20f });
            settings.PowerPickup = Pickup(PickupKind.Power);
            entityManager.SetComponentData(spawner, settings);
            Tick(61);
            entityManager.SetComponentData(Holes()[0], new Health { Value = 0, Max = settings.Health });
            var enemy = entityManager.CreateEntity(typeof(EnemyTag), typeof(Dead), typeof(Health), typeof(LocalTransform));
            entityManager.AddComponentData(enemy, new Drop
            {
                PowerPrefab = settings.PowerPickup, PowerChance = power ? 1f : 0f,
                HealthPrefab = Pickup(PickupKind.Health), HealthChance = power ? 0f : 1f,
            });
            world.SetTime(new TimeData(time, Step));
            system.Update(world.Unmanaged);
            drops.Update(world.Unmanaged);
            commands.Update();

            using var pickups = entityManager.CreateEntityQuery(typeof(Pickup));
            using var state = entityManager.CreateEntityQuery(typeof(GameState));
            Assert.That(pickups.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(pickups.GetSingleton<Pickup>().Kind, Is.EqualTo(PickupKind.Power));
            Assert.That(state.GetSingleton<GameState>().NextPowerDropAt, Is.EqualTo(20f));
        }

        [Test]
        public void Update_ShotDownWithTheBoardFull_LeavesNothing()
        {
            entityManager.CreateSingleton(new WinRules { MaxPickups = 1 });
            var onBoard = entityManager.CreateEntity(typeof(Pickup), typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(onBoard, false);
            settings.HealthPickup = Pickup(PickupKind.Health);
            settings.PowerPickup = Pickup(PickupKind.Power);
            entityManager.SetComponentData(spawner, settings);
            Tick(1);
            var hole = Holes()[0];
            Tick(60);
            entityManager.SetComponentData(hole, new Health { Value = 0, Max = settings.Health });

            Tick(2);

            Assert.That(entityManager.CreateEntityQuery(typeof(Pickup)).CalculateEntityCount(), Is.EqualTo(1), "only the one already there");
        }

        [Test]
        public void Update_ShotDown_EachBurstingLinkLeavesItsScarWhereItWas()
        {
            Tick(1);
            var hole = Holes()[0];
            Tick(4 * 60);
            entityManager.SetComponentData(hole, new Health { Value = 0, Max = settings.Health });

            var bursts = 0;
            var scars = 0;
            for (var i = 0; i < 4 * 60 && entityManager.Exists(hole); i++)
            {
                Tick(1);
                var events = entityManager.GetBuffer<ExplosionEvent>(effects);
                var marks = entityManager.GetBuffer<ScarMark>(effects);
                Assert.That(marks.Length, Is.EqualTo(events.Length), "a scar for every burst");
                for (var m = 0; m < marks.Length; m++)
                {
                    Assert.That(math.distance(marks[m].Position, events[m].Position), Is.LessThan(1e-4f), "where the link burst");
                    Assert.That(marks[m].Color, Is.EqualTo(new float4(1.3f, 0.3f, 0.85f, 1f)));
                }

                bursts += events.Length;
                scars += marks.Length;
                events.Clear();
                marks.Clear();
            }

            Assert.That(bursts, Is.GreaterThan(10));
            Assert.That(scars, Is.EqualTo(bursts));
        }

        [Test]
        public void Update_AtTheWavesEnd_TheWormsGoBackDown_WithoutABurst_AndTheHolesClose()
        {
            settings.WaveDuration = 6f;
            settings.WaveBreak = 10f;
            settings.FirstInterval = settings.LastInterval = 1f;
            entityManager.SetComponentData(spawner, settings);
            Tick(6 * 60 - 2);
            Assert.That(Alive(), Is.EqualTo(3));
            var hole = Holes()[0];
            var health = entityManager.GetComponentData<Health>(hole).Value;

            var bursts = 0;
            var scars = 0;
            for (var i = 0; i < 8 * 60; i++)
            {
                Tick(1);
                bursts += entityManager.GetBuffer<ExplosionEvent>(effects).Length;
                scars += entityManager.GetBuffer<ScarMark>(effects).Length;
            }

            Assert.That(Holes().Length, Is.EqualTo(0), "every hole closed before the break ends");
            Assert.That(bursts, Is.EqualTo(0), "the worms went back in, not shot down");
            Assert.That(scars, Is.EqualTo(0), "and left no scar");
            foreach (var link in entityManager.CreateEntityQuery(typeof(WormLink)).ToEntityArray(Allocator.Temp))
            {
                Assert.That(entityManager.IsComponentEnabled<Dead>(link), Is.True);
            }

            Tick(2 * 60 + 60);
            Assert.That(Holes().Length, Is.GreaterThan(0), "the next wave");
            Assert.That(health, Is.EqualTo(settings.Health));
        }

        [Test]
        public void Update_Withdrawing_TheHeadGoesBackAlongItsPath()
        {
            settings.WaveDuration = 6f;
            entityManager.SetComponentData(spawner, settings);
            Tick(6 * 60 - 2);
            var hole = Holes()[0];
            var before = entityManager.GetComponentData<WormHole>(hole).Emerged;
            Tick(30);

            // Half a second back along its path at the withdrawing speed, in the path's radians.
            var worm = entityManager.GetComponentData<WormHole>(hole);
            var rim = settings.HoleRadius * settings.RimFraction;
            Assert.That(worm.Phase, Is.EqualTo(WormPhase.Withdrawing));
            Assert.That(before - worm.Emerged, Is.EqualTo(28 * Step * settings.WithdrawSpeed / rim).Within(0.2f));
        }

        private Entity Link()
        {
            var entity = entityManager.CreateEntity(
                typeof(Prefab), typeof(EnemyTag), typeof(LocalTransform), typeof(CircleCollider),
                typeof(WormLink), typeof(HealthOwner), typeof(Dead), typeof(Explosion));
            entityManager.SetComponentEnabled<Dead>(entity, false);
            entityManager.SetComponentData(entity, new Explosion { SparkCount = 4 });
            entityManager.AddComponentData(entity, new DeathScar { Shape = scarShape, Color = new float4(1.3f, 0.3f, 0.85f, 1f) });
            return entity;
        }

        private NativeArray<Entity> LiveLinks()
        {
            using var links = entityManager.CreateEntityQuery(typeof(WormLink)).ToEntityArray(Allocator.Temp);
            var live = new NativeList<Entity>(Allocator.Temp);
            foreach (var link in links)
            {
                if (!entityManager.IsComponentEnabled<Dead>(link))
                {
                    live.Add(link);
                }
            }

            return live.AsArray();
        }

        private Entity Pickup(PickupKind kind)
        {
            var entity = entityManager.CreateEntity(typeof(Prefab), typeof(LocalTransform));
            entityManager.AddComponentData(entity, new Pickup { Kind = kind });
            return entity;
        }

        private int Alive()
        {
            var alive = 0;
            foreach (var hole in Holes())
            {
                alive += entityManager.GetComponentData<WormHole>(hole).Phase <= WormPhase.Open ? 1 : 0;
            }

            return alive;
        }

        private NativeArray<Entity> Holes()
        {
            return entityManager.CreateEntityQuery(typeof(WormHole)).ToEntityArray(Allocator.Temp);
        }

        [TestCase(1u)]
        [TestCase(2u)]
        [TestCase(5u)]
        [TestCase(8u)]
        public void Update_WormsLeavingTheirHoles_TheirChainsHoldTogether(uint seed)
        {
            // Edges first: the holes open by the field's edges, where a worm could leave facing out.
            entityManager.SetComponentData(spawner, new WormSpawner { Timer = 0f, Random = Random.CreateFromIndex(seed) });
            settings.FirstInterval = settings.LastInterval = 0.5f;
            entityManager.SetComponentData(spawner, settings);
            var spacing = settings.LinkStep * settings.HoleRadius * settings.RimFraction;
            var widest = 0f;
            var sharpest = 0f;
            for (var i = 0; i < 60 * 12; i++)
            {
                Tick(1);
                widest = math.max(widest, WidestGap());
                sharpest = math.max(sharpest, SharpestBend());
            }

            Assert.That(widest, Is.LessThan(1.5f * spacing), $"neighbouring links {widest:0.00} apart, {spacing:0.00} apart at rest");
            Assert.That(sharpest, Is.LessThan(33f), "out of the hole, the path turns at most 30 degrees a link");
        }

        [Test]
        public void Update_AWormOutOfItsHole_SetsOffTowardTheMiddle()
        {
            Tick(1);
            var hole = entityManager.GetComponentData<GridHole>(Holes()[0]).Position;
            Tick(60 * 4);

            var trail = entityManager.GetBuffer<WormTrail>(Holes()[0]);
            var away = trail[1].Position - trail[0].Position;
            var inward = math.normalize(-hole);
            Assert.That(math.dot(math.normalize(away), inward), Is.GreaterThan(math.cos(math.radians(30f + 1f))), "within the spread");
        }

        // The sharpest turn, in degrees, from one link to the next, the first of them past the rim.
        private float SharpestBend()
        {
            var sharpest = 0f;
            var end = WormMath.SpiralEnd(settings.Turns);
            var links = entityManager.CreateEntityQuery(typeof(WormLink), typeof(LocalTransform)).ToEntityArray(Allocator.Temp);
            foreach (var link in links)
            {
                var a = entityManager.GetComponentData<WormLink>(link);
                if (!entityManager.HasComponent<WormHole>(a.Hole) || WormMath.LinkTheta(entityManager.GetComponentData<WormHole>(a.Hole).Emerged, a.Index, settings.LinkStep) <= end)
                {
                    continue;
                }

                foreach (var other in links)
                {
                    var b = entityManager.GetComponentData<WormLink>(other);
                    if (b.Hole == a.Hole && b.Index == a.Index + 1)
                    {
                        var ahead = math.mul(entityManager.GetComponentData<LocalTransform>(link).Rotation, math.right()).xy;
                        var behind = math.mul(entityManager.GetComponentData<LocalTransform>(other).Rotation, math.right()).xy;
                        sharpest = math.max(sharpest, math.degrees(math.acos(math.clamp(math.dot(ahead, behind), -1f, 1f))));
                    }
                }
            }

            return sharpest;
        }

        // The widest gap between two neighbouring links both out of the centre, across every worm.
        private float WidestGap()
        {
            var widest = 0f;
            var links = entityManager.CreateEntityQuery(typeof(WormLink), typeof(LocalTransform)).ToEntityArray(Allocator.Temp);
            foreach (var link in links)
            {
                var a = entityManager.GetComponentData<WormLink>(link);
                var at = entityManager.GetComponentData<LocalTransform>(link);
                foreach (var other in links)
                {
                    var b = entityManager.GetComponentData<WormLink>(other);
                    var bt = entityManager.GetComponentData<LocalTransform>(other);
                    if (b.Hole == a.Hole && b.Index == a.Index + 1 && at.Scale > 0f && bt.Scale > 0f)
                    {
                        widest = math.max(widest, math.distance(at.Position.xy, bt.Position.xy));
                    }
                }
            }

            return widest;
        }

        // In link order, head first.
        private NativeArray<Entity> Links()
        {
            var links = entityManager.CreateEntityQuery(typeof(WormLink)).ToEntityArray(Allocator.Temp);
            var ordered = new NativeArray<Entity>(links.Length, Allocator.Temp);
            foreach (var link in links)
            {
                ordered[entityManager.GetComponentData<WormLink>(link).Index] = link;
            }

            return ordered;
        }

        private LocalTransform Head()
        {
            return entityManager.GetComponentData<LocalTransform>(Links()[0]);
        }

        private LocalTransform Tail()
        {
            using var links = Links();
            return entityManager.GetComponentData<LocalTransform>(links[links.Length - 1]);
        }

        private void Tick(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                world.SetTime(new TimeData(time, Step));
                time += Step;
                entityManager.GetBuffer<ExplosionEvent>(effects).Clear();
                entityManager.GetBuffer<ScarMark>(effects).Clear();
                system.Update(world.Unmanaged);
                commands.Update();
                entityManager.CompleteAllTrackedJobs();
            }
        }
    }
}
