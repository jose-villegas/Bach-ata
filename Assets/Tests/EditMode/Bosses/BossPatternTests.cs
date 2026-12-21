using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Input;
using BachAta.Player;
using BachAta.Weapons;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [TestCase(937, SpecialKind.Tentacles, 6)]
        [TestCase(19, SpecialKind.Tentacles, 2)]
        [TestCase(26, SpecialKind.Web, 1)]
        [TestCase(41, SpecialKind.Laser, 1)]
        [TestCase(102, SpecialKind.Barrage, 2)]
        public void SpecialUsesOnlyLiveSocketsAndWarnsBeforeContact(int seed, SpecialKind expected, int count)
        {
            PreparePattern(seed);
            var attack = manager.GetComponentData<BossSpecial>(root);
            Assert.That(attack.Kind, Is.EqualTo(expected));
            Assert.That(attack.Mounts.Length, Is.EqualTo(count));
            Assert.That(attack.Active, Is.False);
            Assert.That(attack.Clock, Is.Negative);
            Assert.That(manager.GetComponentData<BossArm>(root).Intent, Is.EqualTo(ArmIntent.None));
            for (var i = 0; i < count; i++)
            {
                var mount = attack.Mounts[i];
                Assert.That(mount.Part, Is.Not.EqualTo(Entity.Null));
                Assert.That(Position(mount.Part), Is.EqualTo(mount.Shoulder));
                Assert.That(attack.Touches(mount.Shoulder, 0.1f), Is.False);
            }
        }

        [Test]
        public void ThreeStaggeredPairsLeaveAlternatingCrossingsAndLosingOneSideOpensItsLane()
        {
            var ship = PreparePattern(937);
            var attack = manager.GetComponentData<BossSpecial>(root);
            for (var i = 0; i < 3; i++)
            {
                attack.Clock = 1.8f + i * attack.Tuning.WaveDelay;
                Assert.That(attack.Segment(i * 2, 0f, out var a, out var b), Is.True);
                Assert.That(attack.Segment(i * 2 + 1, 0f, out _, out var other), Is.True);
                Assert.That(other.x - b.x, Is.EqualTo(attack.Tuning.GateWidth).Within(1e-5f));
                Assert.That(attack.Touches(math.lerp(b, other, 0.5f), 0.2f), Is.False);
                Assert.That(attack.Touches(math.lerp(a, b, 0.5f), 0.1f), Is.True);
                Assert.That(attack.Gap(i), Is.Not.EqualTo(attack.Gap(i + 1)));
            }

            attack.Clock = 1.9f;
            manager.SetComponentData(root, attack);
            attack.Segment(0, 0f, out var start, out var tip);
            var target = math.lerp(start, tip, 0.5f);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(target, 0f)));
            Shoot(attack.Mounts[0].Part, 1000);
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            var remaining = manager.GetComponentData<BossSpecial>(root);
            Assert.That(remaining.Touches(target, 0.1f), Is.False);
            Assert.That(remaining.Segment(1, 0f, out var right, out var end), Is.True);
            Assert.That(remaining.Touches(math.lerp(right, end, 0.5f), 0.1f), Is.True);
        }

        [TestCase(937, false)]
        [TestCase(41, true)]
        [TestCase(41, false)]
        public void SpecialCostsOneHitOrShieldPointAndTheVolleyGuardSeesTheSweep(int seed, bool shielded)
        {
            var ship = PreparePattern(seed);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = 1.7f;
            attack.Segment(0, 0, out var a, out var b);
            var point = math.lerp(a, b, 0.75f);
            var options = DodgeOptions.Create(point, 10f, 4f, 3f, 0.1f, 0f, 0.5f);
            options.Exclude(attack);
            Assert.That(options.Mask, Is.Zero);
            manager.SetComponentData(root, attack);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(point, 0f)));
            manager.AddComponentData(ship, new Shield { Points = shielded ? 2 : 0, Level = 1 });
            Tick<CollisionSystem>();
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(shielded ? 3 : 2));
            Assert.That(manager.GetComponentData<Shield>(ship).Points, Is.EqualTo(shielded ? 1 : 0));
            Assert.That(manager.GetComponentData<BossSpecial>(root).Spent, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WebSlowsBothInputsOnlyInsideItsRimAndReleasesOnLossOrTimeout(bool pointer)
        {
            AddGrid(0f);
            var ship = PreparePattern(26);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var speed = 6f;
            manager.AddComponentData(ship, new PlayerMovement { Speed = speed, FocusSpeed = speed });
            manager.CreateSingleton(new PlayerInput
            {
                HasTarget = pointer,
                Target = new float2(4, -6),
                Move = pointer ? float2.zero : new float2(1f, 0f),
            });
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<WebOutline>(root).SpeedAt(attack.Target), Is.EqualTo(1f));
            attack.Clock = 0f;
            manager.SetComponentData(root, attack);
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<WebOutline>(root).SpeedAt(attack.Target + new float2(0, 4)), Is.EqualTo(1f));
            Tick<PlayerMovementSystem>();
            Assert.That(Position(ship).x, Is.EqualTo(speed / 60f * attack.Tuning.WebSpeed).Within(1e-5f));
            var elapsed = attack;
            elapsed.Clock = elapsed.Tuning.WebSeconds;
            manager.SetComponentData(root, elapsed);
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<WebOutline>(root).SpeedAt(attack.Target), Is.EqualTo(1f));
            manager.SetComponentData(root, attack);
            Tick<GridSystem>();
            Shoot(attack.Mounts[0].Part, 1000);
            Tick<GridSystem>();
            var before = Position(ship);
            Tick<PlayerMovementSystem>();
            Assert.That(Position(ship).x - before.x, Is.EqualTo(speed / 60f).Within(1e-5f));
        }

        [Test]
        public void TheWebFollowsItsVerticesAcrossAScrollWrapAndADeformedRimChangesTheSlowZone()
        {
            var field = AddGrid(0.6f);
            PreparePattern(26);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var grid = manager.GetComponentData<Grid>(field);
            var centre = attack.Web.Centre(grid);
            var rings = attack.Web.Rings;
            Assert.That(rings, Is.EqualTo(4));
            grid.Wraps++;
            Assert.That(attack.Web.Centre(grid), Is.EqualTo(centre - new int2(0, 1)));
            manager.SetComponentData(field, grid);
            attack.Clock = 1f;
            manager.SetComponentData(root, attack);
            var edge = (centre.y - 1) * grid.Columns + centre.x + rings;
            var inside = grid.Rest(edge) - new float2(0.15f, 0f);
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<WebOutline>(root).SpeedAt(inside), Is.LessThan(1f));
            var offsets = manager.GetBuffer<GridDisplacement>(field);
            offsets[edge] = new GridDisplacement { Value = new float2(-0.4f, 0f) };
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<WebOutline>(root).SpeedAt(inside), Is.EqualTo(1f));
        }

        [Test]
        public void WebWindsIntoTheGridInsideACircularRimThenLetsTheSpringsGo()
        {
            var field = AddGrid(0f);
            PreparePattern(26);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var grid = manager.GetComponentData<Grid>(field);
            var centre = attack.Web.Centre(grid);
            var rings = attack.Web.Rings;
            var corner = (centre.y + rings) * grid.Columns + centre.x + rings;
            attack.Clock = 0.3f;
            manager.SetComponentData(root, attack);
            Settle(field);
            var displacements = manager.GetBuffer<GridDisplacement>(field);
            var home = centre.y * grid.Columns + centre.x;
            var origin = grid.Rest(home) + displacements[home].Value;
            for (var i = 0; i < rings * 8; i++)
            {
                var cell = centre + BossWeb.Around(rings, i);
                var index = cell.y * grid.Columns + cell.x;
                var position = grid.Rest(index) + displacements[index].Value;
                Assert.That(math.distance(origin, position), Is.EqualTo(attack.Tuning.WebRadius).Within(0.06f));
            }

            var inner = grid.Rest(home + 1) + displacements[home + 1].Value - origin;
            var middle = grid.Rest(home + 2) + displacements[home + 2].Value - origin;
            Assert.That(math.length(inner), Is.LessThan(grid.Spacing * 0.5f));
            Assert.That(math.length(middle), Is.InRange(grid.Spacing, grid.Spacing * 1.6f));
            Assert.That(math.atan2(inner.y, inner.x), Is.LessThan(math.atan2(middle.y, middle.x)));
            Assert.That(math.atan2(middle.y, middle.x), Is.LessThan(math.radians(-30f)));
            Assert.That(displacements[home + rings].Value.y, Is.Zero.Within(0.06f));
            Assert.That(displacements[corner].Value.x, Is.LessThan(-0.3f));
            Shoot(attack.Mounts[0].Part, 1000);
            Settle(field);
            var released = manager.GetBuffer<GridDisplacement>(field);
            Assert.That(math.length(released[corner].Value), Is.LessThan(0.025f));
            Assert.That(math.length(released[home + 1].Value), Is.LessThan(0.025f));
        }

        [TestCase(0.35f)]
        [TestCase(0.5f)]
        [TestCase(1f)]
        public void WebTightensDuringTheWarningWithoutTwistingTheSlowdownBoundary(float spacing)
        {
            var settings = EnemySpawnerAuthoring.DefaultBoss.Specials;
            var grid = new Grid { Columns = 32, Rows = 48, Spacing = spacing };
            var web = new BossWeb();
            web.Attach(grid, float2.zero, settings);
            var flat = settings;
            flat.WebDepth = 0f;
            flat.WebTwistDegrees = 0f;
            var offset = new int2(1, 0);
            var rest = (float2)offset * spacing;
            var half = rest + web.Pull(offset, spacing, 0.5f, settings);
            var full = rest + web.Pull(offset, spacing, 1f, settings);
            Assert.That(web.Pull(offset, spacing, 0f, settings), Is.EqualTo(float2.zero));
            Assert.That(math.length(half), Is.LessThan(spacing));
            Assert.That(math.length(full), Is.LessThan(math.length(half)));
            Assert.That(half.y, Is.Negative);
            Assert.That(math.atan2(full.y, full.x), Is.LessThan(math.atan2(half.y, half.x)));
            for (var i = 0; i < web.Rings * 8; i++)
            {
                var edge = BossWeb.Around(web.Rings, i);
                var original = web.Pull(edge, spacing, 1f, flat);
                Assert.That(math.distance(web.Pull(edge, spacing, 1f, settings), original), Is.LessThan(1e-5f));
            }
        }

        [Test]
        public void WebColourFadesAcrossTheOuterSpringsWithoutSlowingTheShipThere()
        {
            var field = AddGrid(0f);
            PreparePattern(26);
            var grid = manager.GetComponentData<Grid>(field);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            var cell = attack.Web.Centre(grid);
            var centre = grid.Rest(cell.y * grid.Columns + cell.x);
            attack.Clock = -attack.Tuning.Warning * 0.5f;
            var warning = new GridRenderSystem.WebTint(attack, settings, centre, grid.Spacing);
            Assert.That(warning.Color(centre, 1f).xyz, Is.EqualTo(settings.Drive.Tint * 0.5f));

            attack.Clock = 0f;
            manager.SetComponentData(root, attack);
            Settle(field);
            var web = new GridRenderSystem.WebTint(attack, settings, centre, grid.Spacing);
            var zone = manager.GetComponentData<WebOutline>(root);
            var edge = centre + new float2(attack.Tuning.WebRadius, 0f);
            var step = new float2(grid.Spacing, 0f);
            var rim = web.Color(edge, 1f);
            var near = web.Color(edge + step, 1f);
            var far = web.Color(edge + 2f * step, 1f);
            Assert.That(web.Color(centre, 1f).xyz, Is.EqualTo(settings.Specials.WebTint));
            Assert.That(rim.z, Is.LessThan(settings.Specials.WebTint.z));
            Assert.That(near.z, Is.InRange(far.z, rim.z));
            Assert.That(far.z, Is.Positive);
            Assert.That(near.w, Is.LessThan(far.w));
            Assert.That(zone.SpeedAt(edge + step), Is.EqualTo(1f));
            Assert.That(zone.SpeedAt(edge - step), Is.LessThan(1f));
            var plain = new float4(0f, 0f, 0f, 3f);
            Assert.That(web.Color(edge + 4f * step, 3f), Is.EqualTo(plain));
            Assert.That(default(GridRenderSystem.WebTint).Color(centre, 3f), Is.EqualTo(plain));
        }

        [Test]
        public void BarrageAlternatesTwoCounterRotatingGunsThenRestoresNormalFire()
        {
            PreparePattern(102);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var gun = attack.Mounts[0].Part;
            var original = manager.GetComponentData<Emitter>(gun);
            using var bullets = manager.CreateEntityQuery(typeof(EnemyBulletTag));
            attack.Clock = -0.01f;
            manager.SetComponentData(root, attack);
            Tick<BossMotionSystem>();
            var left = manager.GetComponentData<Emitter>(gun);
            var right = manager.GetComponentData<Emitter>(attack.Mounts[1].Part);
            Assert.That(left.Count, Is.EqualTo(attack.Tuning.Shots));
            Assert.That(left.Timer, Is.LessThan(right.Timer));
            Assert.That(left.SpinRadians, Is.EqualTo(-right.SpinRadians));
            for (var step = 0; step < 120; step++)
            {
                Tick<EmitterSystem>();
                commands.Update();
                Tick<BossMotionSystem>();
            }

            Assert.That(bullets.CalculateEntityCount(), Is.EqualTo(2 * attack.Tuning.BurstCount * attack.Tuning.Shots));
            var restored = manager.GetComponentData<Emitter>(gun);
            Assert.That(restored.Pattern, Is.EqualTo(original.Pattern));
            Assert.That(restored.Count, Is.EqualTo(original.Count));
            Assert.That(restored.Interval, Is.EqualTo(original.Interval));
        }

        [TestCase(171, RouteKind.Swoop)]
        [TestCase(26, RouteKind.Hunt)]
        [TestCase(21, RouteKind.Lunge)]
        [TestCase(937, RouteKind.Weave)]
        [TestCase(23, RouteKind.Strafe)]
        public void RouteIsDrivenByALivePartAndLeavesRoomBelowTheMovingBody(int seed, RouteKind kind)
        {
            var ship = PreparePattern(seed);
            var body = manager.GetComponentData<BossBody>(root);
            Assert.That(body.Route.Kind, Is.EqualTo(kind));
            Assert.That(body.Route.Warning, Is.True);
            var owner = manager.GetBuffer<BossJoint>(root)[body.Route.Source].Part;
            var reach = 0f;
            var prior = float2.zero;
            for (var step = 0; step < 170; step++)
            {
                manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(step < 85 ? 3f : -3f, -6, 0)));
                Tick<BossMotionSystem>();
                var route = manager.GetComponentData<BossBody>(root).Route;
                reach = math.max(reach, math.length(route.Offset));
                Assert.That(math.distance(prior, route.Offset), Is.LessThan(0.35f));
                prior = route.Offset;
                foreach (var joint in manager.GetBuffer<BossJoint>(root))
                {
                    if (joint.Part == Entity.Null)
                    {
                        continue;
                    }

                    var radius = manager.GetComponentData<CircleCollider>(joint.Part).Radius;
                    Assert.That(joint.Position.y - radius, Is.GreaterThanOrEqualTo(-5.601f));
                    Assert.That(math.abs(joint.Position.x) + radius, Is.LessThan(4.501f));
                }
            }

            Assert.That(reach, Is.GreaterThan(kind == RouteKind.Swoop ? 5f : 1f));
            Shoot(owner, 1000);
            for (var i = 0; i < 93; i++)
            {
                Tick<BossMotionSystem>();
            }

            Assert.That(manager.GetComponentData<BossBody>(root).Route.Offset, Is.EqualTo(float2.zero));
        }

        [Test]
        public void HybridCyclesAllEightSpecialsWithoutOverlappingTheOriginalArm()
        {
            PreparePattern(20);
            var seen = new System.Collections.Generic.HashSet<SpecialKind>();
            var armMoves = 0;
            var last = ArmIntent.None;
            for (var frame = 0; frame < 5100; frame++)
            {
                Tick<BossMotionSystem>();
                var attack = manager.GetComponentData<BossSpecial>(root);
                var arm = manager.GetComponentData<BossArm>(root).Intent;
                if (arm != ArmIntent.None && last == ArmIntent.None)
                {
                    armMoves++;
                }

                last = arm;
                if (attack.Active)
                {
                    Assert.That(arm, Is.EqualTo(ArmIntent.None));
                    seen.Add(attack.Kind);
                }
            }

            Assert.That(armMoves, Is.GreaterThanOrEqualTo(2));
            Assert.That(seen, Is.EquivalentTo(new[]
            {
                SpecialKind.Tentacles, SpecialKind.Web, SpecialKind.Laser, SpecialKind.Barrage,
                SpecialKind.ShockRing, SpecialKind.Pincers, SpecialKind.Mines, SpecialKind.Rotor,
            }));
        }

        [Test]
        public void LosingBothWingsDuringWarningCancelsTheDashAndRemovesItFromLaterRoutes()
        {
            PreparePattern(171);
            Assert.That(manager.GetComponentData<BossBody>(root).Route.Kind, Is.EqualTo(RouteKind.Swoop));
            Shoot(Part(BossRole.Projector), 1000);
            Shoot(Part(BossRole.Projector), 1000);
            var hunting = false;
            for (var step = 0; step < 720; step++)
            {
                Tick<BossMotionSystem>();
                var route = manager.GetComponentData<BossBody>(root).Route;
                if (step < 120)
                {
                    Assert.That(route.Offset, Is.EqualTo(float2.zero));
                }
                else
                {
                    Assert.That(route.Kind, Is.Not.EqualTo(RouteKind.Swoop));
                    hunting |= route.Kind == RouteKind.Hunt;
                }
            }

            Assert.That(hunting, Is.True);
        }

        [Test]
        public void DriveLossMidWeaveReducesThrustWithoutJumping()
        {
            PreparePattern(102);
            for (var i = 0; i < 145; i++)
            {
                Tick<BossMotionSystem>();
            }

            var route = manager.GetComponentData<BossBody>(root).Route;
            Assert.That(route.Offset.y, Is.LessThan(-3f));
            var leader = manager.GetBuffer<BossJoint>(root)[route.Source].Part;
            foreach (var joint in manager.GetBuffer<BossJoint>(root))
            {
                if (joint.Role == BossRole.Drive && joint.Part != leader)
                {
                    Shoot(joint.Part, 1000);
                    break;
                }
            }

            Tick<BossMotionSystem>();
            var after = manager.GetComponentData<BossBody>(root);
            Assert.That(after.Travel, Is.LessThan(EnemySpawnerAuthoring.DefaultBoss.Travel));
            Assert.That(math.distance(after.Route.Offset, route.Offset), Is.LessThan(0.2f));
        }

        [TestCase(-4f)]
        [TestCase(0f)]
        [TestCase(4f)]
        public void EvenAtTheWallsThereIsASteerablePathThroughAllThreeRows(float x)
        {
            PreparePattern(937);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Target = new float2(x, -6);
            Assert.That(attack.Gap(0), Is.Not.EqualTo(attack.Gap(1)));
            var position = attack.Target;
            var row = 0;
            for (var i = 0; i < 360; i++)
            {
                attack.Clock += 1f / 60f;
                attack.Segment(row * 2, 0, out var a, out _);
                if (row < 2 && a.y < position.y - attack.Radius - 0.2f)
                {
                    row++;
                }

                position.x += math.clamp(attack.Gap(row) - position.x, -3.5f / 60f, 3.5f / 60f);
                Assert.That(attack.Touches(position, 0.2f), Is.False);
            }

            Assert.That(row, Is.EqualTo(2));
        }

        [Test]
        public void BreakingTheLaserOnContactReleasesBothShipAndGrid()
        {
            var ship = PreparePattern(41);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = 1.8f;
            manager.SetComponentData(root, attack);
            attack.Segment(0, 0f, out var a, out var b);
            var point = math.lerp(a, b, 0.83f);
            var grid = AddGrid(0f);
            var body = manager.GetComponentData<BossBody>(root);
            body.Load = 1f;
            manager.SetComponentData(root, body);
            var cell = Nearest(grid, point);
            Settle(grid);
            Assert.That(manager.GetBuffer<GridDisplacement>(grid)[cell].Value.y, Is.LessThan(-0.02f));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(point, 0f)));
            Shoot(attack.Mounts[0].Part, 1000);
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            Assert.That(manager.GetComponentData<BossSpecial>(root).Touches(point, 0.1f), Is.False);
            Settle(grid);
            Assert.That(math.length(manager.GetBuffer<GridDisplacement>(grid)[cell].Value), Is.LessThan(0.01f));
        }

        [TestCase(171, -3f)]
        [TestCase(21, 3f)]
        public void RamDrivesTheSpringsPastTheTurnAndLeavesTheWakeMovingForward(int seed, float target)
        {
            var field = PrepareRam(seed, target);
            var direction = math.normalize(bodies.GetSingleton<BossBody>().Route.Destination);
            var peak = 0f;
            for (var frame = 0; frame < 135; frame++)
            {
                Tick<BossMotionSystem>();
                Tick<GridSystem>();
                var body = bodies.GetSingleton<BossBody>();
                if (!body.Route.Diving)
                {
                    break;
                }

                var displacements = manager.GetBuffer<GridDisplacement>(field);
                foreach (var displacement in displacements)
                {
                    peak = math.max(peak, math.dot(direction, displacement.Value));
                }

                if (body.Route.Warning)
                {
                    Assert.That(peak, Is.Zero);
                }
            }

            Assert.That(peak, Is.GreaterThan(1f), "the bow should move at least two cells");
            var stop = manager.GetBuffer<BossJoint>(root)[0].Position;
            var ahead = Nearest(field, stop + direction * 3.5f);
            var before = manager.GetBuffer<GridDisplacement>(field)[ahead].Value;
            for (var i = 0; i < 42; i++)
            {
                Tick<BossMotionSystem>();
                Assert.That(bodies.GetSingleton<BossBody>().RamStep, Is.Zero);
                Tick<GridSystem>();
            }

            var after = manager.GetBuffer<GridDisplacement>(field)[ahead].Value;
            Assert.That(math.dot(direction, after - before), Is.GreaterThan(0.15f));
            Settle(field);
            Assert.That(math.length(manager.GetBuffer<GridDisplacement>(field)[ahead].Value), Is.LessThan(0.02f));
        }

        [TestCase(26)]
        [TestCase(937)]
        [TestCase(23)]
        public void NonRammingRoutesDoNotShoveTheGrid(int seed)
        {
            PreparePattern(seed);
            for (var i = 0; i < 230; i++)
            {
                Tick<BossMotionSystem>();
                Assert.That(bodies.GetSingleton<BossBody>().RamStep, Is.Zero);
            }
        }

        [Test]
        public void BreakingTheLeadModuleStopsTheShoveOnTheSameTick()
        {
            var field = PrepareRam(21, 3f);
            for (var i = 0; i < 75; i++)
            {
                Tick<BossMotionSystem>();
            }

            var body = bodies.GetSingleton<BossBody>();
            Assert.That(body.RamStep, Is.Positive);
            Shoot(manager.GetBuffer<BossJoint>(root)[body.Route.Source].Part, 1000);
            Tick<GridSystem>();
            foreach (var velocity in manager.GetBuffer<GridVelocity>(field))
            {
                Assert.That(velocity.Value, Is.EqualTo(float2.zero));
            }
        }

        [Test]
        public void ConvergingImpulsesCannotFoldTheGridUnderADivingBoss()
        {
            PreparePattern(26);
            var entity = AddGrid(0.6f);
            var grid = manager.GetComponentData<Grid>(entity);
            var centre = Nearest(entity, float2.zero);
            var speeds = manager.GetBuffer<GridVelocity>(entity);
            speeds[centre] = new GridVelocity { Value = new float2(30f, 30f) };
            speeds[centre + 1] = new GridVelocity { Value = new float2(-30f, 0f) };
            speeds[centre + grid.Columns] = new GridVelocity { Value = new float2(0f, -30f) };
            Tick<GridSystem>();
            var offsets = manager.GetBuffer<GridDisplacement>(entity);
            var min = grid.Spacing * EnemySpawnerAuthoring.DefaultBoss.Weight.MinSpacingFraction;
            // Driving both axes all the way to the minimum would invert the shared triangle.
            var horizontal = grid.Spacing + offsets[centre + 1].Value.x - offsets[centre].Value.x;
            var vertical = grid.Spacing + offsets[centre + grid.Columns].Value.y - offsets[centre].Value.y;
            Assert.That(horizontal, Is.InRange(min, grid.Spacing * .5f));
            Assert.That(vertical, Is.InRange(min, grid.Spacing * .5f));
            Assert.That(MinimumArea(grid, offsets), Is.GreaterThanOrEqualTo(min * min));
        }

        [TestCase(41)]
        [TestCase(937)]
        public void VolleyGuardRejectsWaitingInAnApproachingSweepButKeepsAnExit(int seed)
        {
            PreparePattern(seed);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = 1.2f;
            attack.Segment(0, 0.35f, out var a, out var b);
            var point = math.lerp(a, b, 0.75f);
            Assert.That(attack.Touches(point, 0.15f), Is.False);
            var options = DodgeOptions.Create(point, new float2(4, 7.5f), 9f, 3.5f, 0.15f, 0.15f, 0.4f);
            Assert.That(options.Mask & 1u, Is.EqualTo(1));
            options.Exclude(attack);
            Assert.That(options.Mask & 1u, Is.Zero);
            Assert.That(options.Mask, Is.Not.Zero);
        }

        [Test]
        public void HuntChangesDirectionWithTheShipWhileWebStaysAtTheWarnedPosition()
        {
            var ship = PreparePattern(26);
            var target = Position(ship);
            var previous = 0f;
            for (var frame = 0; frame < 165; frame++)
            {
                manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(frame < 100 ? 4 : -4, -1, 0)));
                Tick<BossMotionSystem>();
                var attack = manager.GetComponentData<BossSpecial>(root);
                Assert.That(attack.Target, Is.EqualTo(target));
                if (frame == 99)
                {
                    previous = manager.GetComponentData<BossBody>(root).Route.Offset.x;
                }
            }

            var current = manager.GetComponentData<BossBody>(root).Route;
            Assert.That(previous, Is.Positive);
            Assert.That(current.Destination.x, Is.Negative);
            Assert.That(current.Offset.x, Is.LessThan(previous));
        }

        [Test]
        public void ClawsFoldAtTheEdgeDuringAStrafe()
        {
            PreparePattern(769);
            var worst = 0f;
            var strafed = false;
            for (var frame = 0; frame < 1200; frame++)
            {
                Tick<BossMotionSystem>();
                var body = manager.GetComponentData<BossBody>(root);
                if (body.Route.Kind != RouteKind.Strafe)
                {
                    continue;
                }

                strafed = true;
                var joints = manager.GetBuffer<BossJoint>(root);
                foreach (var plate in manager.GetBuffer<BossPlate>(root))
                {
                    var span = plate.Pose(joints, body.Scale);
                    var tip = span.Centre + math.normalizesafe(span.Axis) * (span.Size.x * 0.5f);
                    worst = math.max(worst, math.abs(tip.x));
                }
            }

            Assert.That(strafed, Is.True);
            Assert.That(worst, Is.LessThanOrEqualTo(4.5f));
        }

        [TestCase(937, 0)]
        [TestCase(937, 4)]
        [TestCase(26, 0)]
        [TestCase(41, 0)]
        public void EachSpecialMountLoadsAndReleasesAtItsOwnBeat(int seed, int index)
        {
            PreparePattern(seed);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var joint = attack.Mounts[index].Joint;
            var start = index / 2 * attack.Tuning.WaveDelay;
            attack.Clock = start - attack.Tuning.Warning;
            manager.SetComponentData(root, attack);
            Tick<BossPulseSystem>();
            Assert.That(manager.GetBuffer<BossJoint>(root)[joint].Pulse.Charge, Is.Zero.Within(1e-5f));
            attack.Clock = start - 0.1f;
            manager.SetComponentData(root, attack);
            Tick<BossPulseSystem>();
            var loaded = manager.GetBuffer<BossJoint>(root)[joint].Pulse;
            Assert.That(loaded.Charge, Is.GreaterThan(0.9f));
            Assert.That(loaded.Release, Is.Zero);
            attack.Clock = start;
            manager.SetComponentData(root, attack);
            Tick<BossPulseSystem>();
            var fired = manager.GetBuffer<BossJoint>(root)[joint].Pulse;
            Assert.That(fired.Release, Is.EqualTo(1f));
            Assert.That(fired.Charge, Is.Zero);
        }

        [Test]
        public void OrdinaryGunDrawsSpringsInThenKicksThemBackOnlyWhenItFires()
        {
            var grid = AddGrid(0f);
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Weight.Modules = 0f;
            settings.Weight.Armor = 0f;
            settings.Weight.Pull = 0f;
            settings.Weight.SettleSeconds = 0f;
            config.SetSingleton(settings);
            Start(BossGoal.Core, 102);
            var gun = Part(BossRole.Spiral);
            var cell = Nearest(grid, Position(gun));
            var emitter = manager.GetComponentData<Emitter>(gun);
            emitter.Timer = 0.01f;
            manager.SetComponentData(gun, emitter);
            Tick<BossPulseSystem>();
            Settle(grid);
            Assert.That(manager.GetBuffer<GridDisplacement>(grid)[cell].Value.y, Is.LessThan(-0.1f));
            Tick<EmitterSystem>();
            commands.Update();
            Tick<BossPulseSystem>();
            Settle(grid);
            Assert.That(manager.GetBuffer<GridDisplacement>(grid)[cell].Value.y, Is.GreaterThan(0.1f));
            emitter.Timer = emitter.Interval;
            emitter.SinceFired = float.MaxValue;
            manager.SetComponentData(gun, emitter);
            Tick<BossPulseSystem>();
            Settle(grid);
            Assert.That(math.abs(manager.GetBuffer<GridDisplacement>(grid)[cell].Value.y), Is.LessThan(0.02f));
        }

        private Entity PrepareRam(int seed, float target)
        {
            var field = AddGrid(0f);
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Routes.FirstMove = 0f;
            settings.Specials.FirstMove = 30f;
            settings.Arms.FirstMove = 30f;
            settings.Heartbeat.RippleKick = 0f;
            settings.Weight.Armor = 0f;
            settings.Weight.Modules = 0f;
            config.SetSingleton(settings);
            Start(BossGoal.Core, (uint)seed);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(target, -6f, 0f)));
            Tick<BossMotionSystem>();
            return field;
        }

        private Entity PreparePattern(int seed)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            settings.Routes.FirstMove = 0f;
            settings.Specials.FirstMove = 0f;
            config.SetSingleton(settings);
            Start(BossGoal.Core, (uint)seed);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0, -6f, 0)));
            manager.SetComponentData(ship, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(ship, new Health { Value = 3 });
            Tick<BossMotionSystem>();
            return ship;
        }
    }
}
