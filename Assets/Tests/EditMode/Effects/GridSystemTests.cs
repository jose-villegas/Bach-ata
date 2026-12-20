using BachAta.Combat;
using BachAta.Effects;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Effects
{
    internal class GridSystemTests
    {
        private const float Step = 1f / 60f;

        private World world;
        private EntityManager entityManager;
        private SystemHandle system;
        private Entity grid;
        private Entity effects;
        private GridHole hole;

        [SetUp]
        public void SetUp()
        {
            world = new World("GridSystemTest");
            entityManager = world.EntityManager;
            system = world.CreateSystem<GridSystem>();

            // 11 x 11 points, 1 unit apart, centred on the origin; no scroll unless a test sets it.
            grid = entityManager.CreateEntity(typeof(Grid));
            entityManager.SetComponentData(grid, new Grid
            {
                Columns = 11, Rows = 11, Spacing = 1f, Origin = new float2(-5f, -5f),
                Stiffness = 60f, Anchor = 4f, Damping = 2.5f,
                ExplosionRadius = 1.5f, ExplosionRadiusPerTrauma = 5f, ExplosionKickPerTrauma = 40f,
                BulletStrength = 60f, PlayerBulletGrowth = 2f,
            });
            entityManager.AddBuffer<GridDisplacement>(grid).Resize(121, Unity.Collections.NativeArrayOptions.ClearMemory);
            entityManager.AddBuffer<GridVelocity>(grid).Resize(121, Unity.Collections.NativeArrayOptions.ClearMemory);

            effects = entityManager.CreateEntity(typeof(ScreenShake));
            entityManager.AddBuffer<ExplosionEvent>(effects);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void Update_LoomPullsRowsTogetherAndLeavesTheGapLoose()
        {
            var fold = entityManager.CreateEntity(typeof(LoomFold), typeof(Dead));
            entityManager.SetComponentEnabled<Dead>(fold, false);
            entityManager.SetComponentData(fold, new LoomFold
            {
                Age = 2f, Side = 1f, Centre = new float2(1.4f, 0f),
                Settings = new LoomSettings { Warning = 1f, PullRadius = 2.2f, PullStrength = 0.83f, CoreRadius = 0.4f }
            });
            var other = entityManager.Instantiate(fold);
            var left = entityManager.GetComponentData<LoomFold>(fold);
            left.Side = -1f;
            left.Centre.x *= -1f;
            entityManager.SetComponentData(other, left);
            // Neighbour springs move the gap briefly before settling to the held shape.
            Tick(240);
            Assert.That(Displacement(8, 6).y, Is.Negative);
            Assert.That(Displacement(8, 4).y, Is.Positive);
            Assert.That(math.abs(Displacement(5, 6).y), Is.LessThan(0.01f));
            entityManager.SetComponentEnabled<Dead>(fold, true);
            Tick(240);
            Assert.That(math.abs(Displacement(8, 6).y), Is.LessThan(0.01f));
            Assert.That(Displacement(2, 6).y, Is.LessThan(-0.2f), "the left diamond still pulls");
        }

        [Test]
        public void Update_LoomWarpsSpawnPointThenDentsTheRowAlongTheGrowingThread()
        {
            var fold = new LoomFold
            {
                Centre = new float2(1f, 0f), Width = 5f, Side = 1f, Age = 0.3f,
                Settings = new LoomSettings
                {
                    WarpSeconds = 0.3f, GrowSeconds = 0.25f, WeaveSeconds = 0.65f, Warning = 1.35f,
                    PullRadius = 2.2f, PullStrength = 0.83f, CoreRadius = 0.5f, GapWidth = 2f
                }
            };
            var near = new float2(2f, 0f);
            var far = new float2(5f, 1f);
            Assert.That(fold.Pull(near).x, Is.Negative);
            Assert.That(fold.Pull(far), Is.EqualTo(float2.zero));
            Assert.That(fold.VisibleLength, Is.Zero);
            fold.Age = 0.875f;
            Assert.That(fold.VisibleLength, Is.EqualTo(2f).Within(1e-5f));
            Assert.That(fold.Pull(new float2(3f, 1f)).y, Is.Negative);
            Assert.That(fold.Pull(far).y, Is.Zero);
            fold.Age = 1.3f;
            Assert.That(fold.Pull(far).y, Is.LessThan(-0.4f));
            Assert.That(fold.Moving, Is.False);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void Update_BrokenLoom_LaunchesTwoVerticalWavesOnlyAlongItsThread(int side)
        {
            var commands = world.CreateSystemManaged<EndFixedStepSimulationEntityCommandBufferSystem>();
            var release = world.CreateSystem<LoomDissolveSystem>();
            var death = world.CreateSystem<DeathSystem>();
            var diamond = entityManager.CreateEntity(typeof(LoomFold), typeof(Dead));
            entityManager.SetComponentData(diamond, new LoomFold
            {
                Centre = new float2(side, 0f), Side = side, Width = 4.5f, Age = 2f,
                Settings = new LoomSettings { Warning = 1f, Sweep = 3f, CoreRadius = 0.5f, PullRadius = 2.2f, ReleaseKick = 14f }
            });
            release.Update(world.Unmanaged);
            death.Update(world.Unmanaged);
            commands.Update();

            var column = 5 + side * 3;
            var velocity = entityManager.GetBuffer<GridVelocity>(grid);
            Assert.That(velocity[6 * 11 + column].Value.y, Is.GreaterThan(13f));
            Assert.That(velocity[4 * 11 + column].Value.y, Is.LessThan(-13f));
            Assert.That(velocity[6 * 11 + 5].Value, Is.EqualTo(float2.zero));
            Assert.That(velocity[6 * 11 + 5 - side * 3].Value, Is.EqualTo(float2.zero));
            Assert.That(velocity[8 * 11 + column].Value, Is.EqualTo(float2.zero));
            Tick(15);
            Assert.That(Displacement(column, 8).y, Is.GreaterThan(0.1f));
            Assert.That(Displacement(column, 2).y, Is.LessThan(-0.1f));
        }

        [Test]
        public void Push_InsideRadius_PointsAwayAndFadesWithDistance()
        {
            var near = GridSystem.Push(new float2(1f, 0f), float2.zero, 4f, 10f);
            var far = GridSystem.Push(new float2(3f, 0f), float2.zero, 4f, 10f);

            Assert.That(near.x, Is.GreaterThan(far.x));
            Assert.That(far.x, Is.GreaterThan(0f));
            Assert.That(GridSystem.Push(new float2(5f, 0f), float2.zero, 4f, 10f), Is.EqualTo(float2.zero));
        }

        [Test]
        public void Update_Explosion_PushesNearbyPointsOutward()
        {
            entityManager.GetBuffer<ExplosionEvent>(effects).Add(new ExplosionEvent
            {
                Position = float2.zero,
                Explosion = new Explosion { Trauma = 0.5f },
            });

            Tick(3);

            // The point one unit right of the centre (column 6, row 5) moved right, away from the blast.
            Assert.That(Displacement(6, 5).x, Is.GreaterThan(0f));
            Assert.That(Displacement(4, 5).x, Is.LessThan(0f));
        }

        [Test]
        public void Update_Bullet_PushesTheFourPointsAroundItAway()
        {
            // Between columns 5 and 6 and rows 5 and 6 (world x 0..1, y 0..1), nearer the lower-left point.
            var bullet = entityManager.CreateEntity(typeof(EnemyBulletTag), typeof(LocalTransform));
            entityManager.SetComponentData(bullet, LocalTransform.FromPosition(new float3(0.25f, 0.25f, 0f)));

            Tick(1);

            Assert.That(Displacement(5, 5).x, Is.LessThan(0f), "lower-left pushed left");
            Assert.That(Displacement(6, 6).x, Is.GreaterThan(0f), "upper-right pushed right");
            Assert.That(math.length(Displacement(5, 5)), Is.GreaterThan(math.length(Displacement(6, 6))), "nearer moves more");
        }

        [Test]
        public void BulletPush_PlayerBulletsGrowPerLevel_EnemyBulletsDoNot()
        {
            Assert.That(GridSystem.BulletPush(10f, 1.5f, 0, true), Is.EqualTo(10f));
            Assert.That(GridSystem.BulletPush(10f, 1.5f, 2, true), Is.EqualTo(22.5f).Within(1e-4f));
            Assert.That(GridSystem.BulletPush(10f, 1.5f, 2, false), Is.EqualTo(10f));
        }

        [Test]
        public void Update_PoweredUpPlayerBullet_PushesHarderThanAnEnemyBullet()
        {
            var player = entityManager.CreateEntity(typeof(PlayerTag), typeof(WeaponLevel));
            entityManager.SetComponentData(player, new WeaponLevel { Level = 2 });
            var shot = entityManager.CreateEntity(typeof(PlayerBulletTag), typeof(LocalTransform));
            entityManager.SetComponentData(shot, LocalTransform.FromPosition(new float3(-2.75f, 0.25f, 0f)));
            var enemyShot = entityManager.CreateEntity(typeof(EnemyBulletTag), typeof(LocalTransform));
            entityManager.SetComponentData(enemyShot, LocalTransform.FromPosition(new float3(2.25f, 0.25f, 0f)));

            Tick(1);

            // Same spot within their cells, far enough apart not to share points: growth 2, level 2 = 4x.
            var powered = math.length(Displacement(2, 5));
            var plain = math.length(Displacement(7, 5));
            Assert.That(powered, Is.EqualTo(plain * 4f).Within(plain * 0.01f));
        }

        [Test]
        public void Update_ShockwaveRing_PushesPointsOnItOutward_LeavesFarPointsAlone()
        {
            entityManager.AddComponentData(effects, new Shockwave { Origin = float2.zero, Radius = 2f, Active = true });
            entityManager.SetComponentData(entityManager.CreateEntity(typeof(ShockwaveSettings)), new ShockwaveSettings { GridBand = 1f, GridKick = 60f });

            Tick(1);

            // (2, 0) sits on the ring: pushed away from its centre. (-5, 0) is 3 units past it.
            Assert.That(Displacement(7, 5).x, Is.GreaterThan(0f));
            Assert.That(Displacement(0, 5), Is.EqualTo(float2.zero));
        }

        [Test]
        public void Update_AfterPush_SettlesBackToRest()
        {
            entityManager.GetBuffer<GridDisplacement>(grid).ElementAt(60).Value = new float2(0.5f, 0.5f);

            Tick(600);

            Assert.That(math.length(Displacement(5, 5)), Is.LessThan(0.01f));
        }

        [Test]
        public void Hold_HolePullsIn_BulgePushesOut_NothingAtCentreOrPastTheRadius()
        {
            Assert.That(GridSystem.Hold(new float2(1f, 0f), float2.zero, 4f, -0.9f).x, Is.LessThan(0f), "a hole pulls toward the centre");
            Assert.That(GridSystem.Hold(new float2(1f, 0f), float2.zero, 4f, 0.5f).x, Is.GreaterThan(0f), "a bulge pushes away");
            Assert.That(GridSystem.Hold(float2.zero, float2.zero, 4f, -0.9f), Is.EqualTo(float2.zero));
            Assert.That(GridSystem.Hold(new float2(4f, 0f), float2.zero, 4f, -0.9f), Is.EqualTo(float2.zero));
            Assert.That(GridSystem.Hold(new float2(5f, 0f), float2.zero, 4f, -0.9f), Is.EqualTo(float2.zero));
        }

        [Test]
        public void Hold_DeepHole_InnerPointsFallMostOfTheWayToTheCentre()
        {
            // A point a quarter of the radius out ends up within 15% of where it started.
            var held = 1f + GridSystem.Hold(new float2(1f, 0f), float2.zero, 4f, GridSystem.MinHoldStrength).x;

            Assert.That(held, Is.LessThan(0.15f));
            Assert.That(held, Is.GreaterThan(0f), "it stays on its own side");
        }

        [Test]
        public void Hold_NearTheEdge_BlendsIntoTheFlatGridWithNoKink()
        {
            // Halving the gap to the edge quarters the push: it eases in with no slope at the join.
            var nearer = GridSystem.Hold(new float2(3.96f, 0f), float2.zero, 4f, GridSystem.MinHoldStrength).x;
            var further = GridSystem.Hold(new float2(3.92f, 0f), float2.zero, 4f, GridSystem.MinHoldStrength).x;

            Assert.That(nearer / further, Is.LessThan(0.3f));
        }

        [TestCase(GridSystem.MinHoldStrength)]
        [TestCase(GridSystem.MaxHoldStrength)]
        public void Hold_AtEitherLimit_LinesNeverCross(float strength)
        {
            var previous = 0f;
            for (var step = 1; step <= 400; step++)
            {
                var distance = step * 0.01f;
                var held = distance + GridSystem.Hold(new float2(distance, 0f), float2.zero, 4f, strength).x;
                Assert.That(held, Is.GreaterThan(previous), $"a point {distance} out passed the one before it");
                previous = held;
            }
        }

        [Test]
        public void Hold_Twist_TurnsPointsWithoutMovingThemInOrOut()
        {
            var point = new float2(1f, 0f);
            var turned = point + GridSystem.Hold(point, float2.zero, 4f, 0f, 1f);

            Assert.That(math.length(turned), Is.EqualTo(1f).Within(1e-5f), "a ring only turns");
            Assert.That(turned.y, Is.GreaterThan(0.5f), "a positive twist turns it anticlockwise");
            Assert.That(GridSystem.Hold(new float2(4f, 0f), float2.zero, 4f, 0f, 1f), Is.EqualTo(float2.zero));
        }

        [Test]
        public void Hold_DeepTwistedHole_PointsAlongARayKeepTheirOrder()
        {
            // Twisting each ring by its own angle is one-to-one, so only the in-and-out order matters.
            var previous = 0f;
            for (var distance = 0.02f; distance < 4f; distance += 0.02f)
            {
                var point = new float2(distance, 0f);
                var held = math.length(point + GridSystem.Hold(point, float2.zero, 4f, GridSystem.MinHoldStrength, -1.5f));
                Assert.That(held, Is.GreaterThan(previous), $"at {distance}");
                previous = held;
            }
        }

        [Test]
        public void Update_TwoHoles_EachHoldsItsOwnPatch()
        {
            HoldAt(new float2(-3f, 0f), 2f, -0.9f);
            entityManager.SetComponentData(entityManager.CreateEntity(typeof(GridHole)), new GridHole { Position = new float2(3f, 0f), Radius = 2f, Strength = -0.9f, Twist = 1f });

            Tick(600);

            AssertHeld(3, 5);
            var held = GridSystem.Hold(new float2(2f, 1f), new float2(3f, 0f), 2f, -0.9f, 1f);
            Assert.That(math.distance(Displacement(7, 6), held), Is.LessThan(0.01f), "the second hole holds its patch, twisted");
        }

        [Test]
        public void Update_HoleRemoved_GridSettlesFlat()
        {
            var entity = HoldAt(float2.zero, 4f, -0.9f);
            Tick(600);

            entityManager.DestroyEntity(entity);
            Tick(600);

            Assert.That(math.length(Displacement(6, 5)), Is.LessThan(0.01f));
        }

        [Test]
        public void Update_Hold_SettlesIntoTheHoleAndKeepsIt()
        {
            HoldAt(float2.zero, 4f, -0.9f);

            Tick(600);

            AssertHeld(6, 5);
        }

        [Test]
        public void Update_HoldAndExplosion_SettlesBackIntoTheHole()
        {
            HoldAt(float2.zero, 4f, -0.9f);
            Tick(600);
            entityManager.GetBuffer<ExplosionEvent>(effects).Add(new ExplosionEvent
            {
                Position = new float2(1f, 1f),
                Explosion = new Explosion { Trauma = 1f },
            });
            Tick(1);
            Assert.That(math.distance(Displacement(6, 5), GridSystem.Hold(new float2(1f, 0f), float2.zero, 4f, -0.9f)), Is.GreaterThan(0.01f), "the blast moved the point");

            // ExplosionSystem clears events each frame; this world has none.
            entityManager.GetBuffer<ExplosionEvent>(effects).Clear();
            Tick(600);

            AssertHeld(6, 5);
        }

        [Test]
        public void Update_ScrollPassesSpacing_WrapsAndShiftsRows()
        {
            var settings = entityManager.GetComponentData<Grid>(grid);
            settings.Scroll = 0.99f;
            settings.ScrollSpeed = 1f;
            entityManager.SetComponentData(grid, settings);
            entityManager.GetBuffer<GridDisplacement>(grid).ElementAt(1 * 11 + 3).Value = new float2(0.3f, 0f);

            Tick(1);

            Assert.That(entityManager.GetComponentData<Grid>(grid).Scroll, Is.LessThan(0.1f));
            Assert.That(Displacement(3, 0).x, Is.GreaterThan(0.2f), "row 1's state moved down to row 0");
            Assert.That(entityManager.GetComponentData<Grid>(grid).Wraps, Is.EqualTo(1), "mesh-space rows follow the shift");
        }

        private float2 Displacement(int column, int row)
        {
            return entityManager.GetBuffer<GridDisplacement>(grid)[row * 11 + column].Value;
        }

        [Test]
        public void Update_BehindTheMenu_TheShipFiresTheTopGunsVolleyBackward_AsAWakeWithNoShots()
        {
            var ship = Cruise(GamePhase.Ready, 1f);

            Tick(10);

            var wake = entityManager.GetBuffer<GridWake>(grid);
            Assert.That(wake.Length, Is.EqualTo(6), "two volleys of the top gun's three");
            for (var i = 0; i < wake.Length; i++)
            {
                Assert.That(wake[i].Position.y, Is.LessThan(2.5f), "streaming away behind the ship");
                Assert.That(wake[i].Velocity.y, Is.LessThan(0f));
            }

            // The springs carry some of it ahead, but the push is behind the ship.
            var behind = math.length(entityManager.GetBuffer<GridVelocity>(grid)[7 * 11 + 5].Value);
            var ahead = math.length(entityManager.GetBuffer<GridVelocity>(grid)[10 * 11 + 5].Value);
            Assert.That(behind, Is.GreaterThan(4f * ahead));
            Assert.That(entityManager.Exists(ship), Is.True);
        }

        [Test]
        public void Update_OnceTheRoundStarts_TheShipFiresNoMoreOfItsWake()
        {
            Cruise(GamePhase.Playing, 1f);

            Tick(10);

            Assert.That(entityManager.GetBuffer<GridWake>(grid).Length, Is.EqualTo(0), "flying home, it would run into its own volley");
        }

        [Test]
        public void Update_OnceTheGridHasSettled_TheWakeIsGone()
        {
            Cruise(GamePhase.Playing, 0f);

            Tick(10);

            Assert.That(entityManager.GetBuffer<GridWake>(grid).Length, Is.EqualTo(0));
            Assert.That(entityManager.GetBuffer<GridVelocity>(grid)[7 * 11 + 5].Value, Is.EqualTo(float2.zero));
        }

        // A cruise with no scroll of its own, and a ship at (0, 3) whose top gun fires three shots.
        private Entity Cruise(GamePhase phase, float blend)
        {
            entityManager.CreateSingleton(new GameState { Phase = phase });
            entityManager.AddComponentData(grid, new GridCruise { SettleSeconds = 1f, Blend = blend, WakeStrength = 1f });
            entityManager.AddComponent<GridWakeClock>(grid);
            entityManager.AddBuffer<GridWake>(grid);

            var ship = entityManager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(Weapon));
            entityManager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0f, 3f, 0f)));
            entityManager.SetComponentData(ship, new Weapon { BulletSpeed = 6f, MuzzleOffset = 0.5f });
            var stats = entityManager.AddBuffer<WeaponLevelStats>(ship);
            stats.Add(new WeaponLevelStats { Count = 1, Interval = 0.2f });
            stats.Add(new WeaponLevelStats { Count = 3, SpreadRadians = 0.6f, Interval = 0.1f });
            return ship;
        }

        private Entity HoldAt(float2 centre, float radius, float strength)
        {
            hole = new GridHole { Position = centre, Radius = radius, Strength = strength };
            var entity = entityManager.CreateEntity(typeof(GridHole));
            entityManager.SetComponentData(entity, hole);
            return entity;
        }

        // The grid is centred on the origin with no scroll, so a point's rest is (column - 5, row - 5).
        private void AssertHeld(int column, int row)
        {
            var held = GridSystem.Hold(new float2(column - 5, row - 5), hole.Position, hole.Radius, hole.Strength);
            Assert.That(math.length(held), Is.GreaterThan(0.1f), "the point is inside the hold");
            Assert.That(math.distance(Displacement(column, row), held), Is.LessThan(0.01f));
        }

        private void Tick(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                world.SetTime(new TimeData(i * Step, Step));
                system.Update(world.Unmanaged);
                entityManager.CompleteAllTrackedJobs();
            }
        }
    }
}
