using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [Test]
        public void RingPushesAnArcOutwardWithoutClosingTheEscapeGap()
        {
            var field = AddGrid(0f);
            StartPattern(SpecialKind.ShockRing);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = attack.Tuning.SweepTime * 0.4f;
            manager.SetComponentData(root, attack);
            Settle(field);
            var rim = attack.Hazard(0).A - attack.Pivot;
            var gap = math.normalizesafe(rim + attack.Hazard(attack.Pieces - 1).B - attack.Pivot);
            var opening = attack.Pivot + gap * math.length(rim);
            var opposite = attack.Pivot - gap * math.length(rim);
            Assert.That(math.length(OffsetAt(field, opening)), Is.LessThan(0.12f));
            Assert.That(math.dot(OffsetAt(field, opposite), -gap), Is.GreaterThan(0.7f));
        }

        [Test]
        public void EachDriveDragsItsOwnColumnsTowardTheClosingJaws()
        {
            var field = AddGrid(0f);
            var ship = StartPattern(SpecialKind.Pincers);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = attack.Tuning.SweepTime * 0.5f;
            manager.SetComponentData(root, attack);
            var left = attack.Target + new float2(-1.5f, 0f);
            var right = attack.Target + new float2(1.5f, 0f);
            Settle(field);
            Assert.That(OffsetAt(field, left).x, Is.GreaterThan(0.7f));
            Assert.That(OffsetAt(field, right).x, Is.LessThan(-0.7f));

            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0f, -7f, 0f)));
            Shoot(attack.Mounts[0].Part, 1000);
            Settle(field);
            Assert.That(math.length(OffsetAt(field, left)), Is.LessThan(0.04f));
            Assert.That(OffsetAt(field, right).x, Is.LessThan(-0.7f));
        }

        [Test]
        public void RotorTwistsTheGridWithTheBladesInEitherDirection()
        {
            var field = AddGrid(0f);
            StartPattern(SpecialKind.Rotor);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = 0f;
            var point = attack.Pivot + new float2(1.5f);
            for (var i = 0; i < 2; i++)
            {
                manager.SetComponentData(root, attack);
                Settle(field);
                var tangent = math.normalize(new float2(-1f, 1f)) * math.sign(attack.RotorTurn);
                Assert.That(math.dot(OffsetAt(field, point), tangent), Is.GreaterThan(0.7f));
                attack.Tuning.Patterns.RotorDegrees *= -1f;
            }
        }

        [TestCase(MineMode.Sequential, 1)]
        [TestCase(MineMode.Simultaneous, 5)]
        public void MineBlastKicksOnceAndPropagatesPastTheDamageZone(MineMode mode, int count)
        {
            var field = AddGrid(0f);
            StartPattern(SpecialKind.Mines, mines: mode);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var near = attack.Target + new float2(0f, -1f);
            var far = attack.Target + new float2(0f, -3f);
            attack.Clock = -0.005f;
            manager.SetComponentData(root, attack);
            Settle(field);
            Assert.That(OffsetAt(field, near).y, Is.GreaterThan(0.4f));
            Tick<BossMotionSystem>();
            Tick<BossPulseSystem>();
            Tick<GridSystem>();
            var burst = manager.GetComponentData<MineBurst>(root);
            Assert.That(burst.Centres.Length, Is.EqualTo(count));
            Assert.That(burst.Progress, Is.Zero);
            var velocity = manager.GetBuffer<GridVelocity>(field)[Nearest(field, near)].Value;
            Assert.That(velocity.y, Is.LessThan(-2f));

            var peak = 0f;
            for (var i = 1; i < 45; i++)
            {
                Tick<BossMotionSystem>();
                Tick<BossPulseSystem>();
                Tick<GridSystem>();
                Assert.That(manager.GetComponentData<BossSpecial>(root).TriggeredMines, Is.Zero);
                peak = math.max(peak, -OffsetAt(field, far).y);
            }

            Assert.That(peak, Is.GreaterThan(0.25f));
            Assert.That(manager.GetComponentData<MineBurst>(root).Centres.Length, Is.Zero);
        }

        [TestCase(SpecialKind.ShockRing, MineMode.Sequential)]
        [TestCase(SpecialKind.Pincers, MineMode.Sequential)]
        [TestCase(SpecialKind.Rotor, MineMode.Sequential)]
        [TestCase(SpecialKind.Mines, MineMode.Sequential)]
        [TestCase(SpecialKind.Mines, MineMode.Simultaneous)]
        public void PatternKeepsBothHalvesOfEachScrollingCellFacingForward(SpecialKind kind, MineMode mode)
        {
            var field = AddGrid(0.6f);
            StartPattern(kind, chain: false, mines: mode);
            var grid = manager.GetComponentData<Grid>(field);
            for (var i = 0; i < 235; i++)
            {
                Tick<BossMotionSystem>();
                Tick<BossPulseSystem>();
                Tick<GridSystem>();
                var area = MinimumArea(grid, manager.GetBuffer<GridDisplacement>(field));
                Assert.That(area, Is.Positive, $"Fold at step {i}");
                if (manager.GetComponentData<BossSpecial>(root).Kind == SpecialKind.None)
                {
                    break;
                }
            }
        }

        [Test]
        public void GlitchFrontSpreadsAfterTheDiscsExpireWithoutAnotherImpact()
        {
            StartPattern(SpecialKind.Mines, mines: MineMode.Simultaneous);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = -0.005f;
            manager.SetComponentData(root, attack);
            Tick<BossMotionSystem>();
            Tick<BossPulseSystem>();
            var start = manager.GetComponentData<MineBurst>(root);
            Assert.That(start.Front, Is.LessThan(start.Radius));
            for (var i = 0; i < 30; i++)
            {
                Tick<BossMotionSystem>();
                Tick<BossPulseSystem>();
            }

            var after = manager.GetComponentData<MineBurst>(root);
            Assert.That(after.Front, Is.GreaterThan(start.Radius * 1.8f));
            Assert.That(after.Centres.Length, Is.EqualTo(5));
            Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(SpecialKind.None));
        }

        [Test]
        public void FiveMinesShareAWarningAndConsumeOnlyOneHit()
        {
            var ship = StartPattern(SpecialKind.Mines, mines: MineMode.Simultaneous);
            var attack = manager.GetComponentData<BossSpecial>(root);
            Assert.That(attack.Pieces, Is.EqualTo(5));
            for (var i = 0; i < attack.Pieces; i++)
            {
                var mine = attack.Hazard(i);
                Assert.That(mine.Elapsed, Is.EqualTo(-attack.Tuning.Warning));
                Assert.That(attack.Touches(mine.A, 0.1f), Is.False);
                Assert.That(attack.Touches(mine.A, 0.1f, attack.Tuning.Warning), Is.True);
                for (var j = 0; j < i; j++)
                {
                    Assert.That(math.distance(mine.A, attack.Hazard(j).A), Is.GreaterThanOrEqualTo(2f * mine.Radius - 0.001f));
                }
            }

            attack.Clock = -0.005f;
            manager.SetComponentData(root, attack);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(attack.MineCentre(4), 0f)));
            Tick<BossMotionSystem>();
            Tick<CollisionSystem>();
            Tick<BossPulseSystem>();
            Assert.That(manager.GetComponentData<MineBurst>(root).Centres.Length, Is.EqualTo(5));
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(2));
            Assert.That(manager.GetComponentData<BossSpecial>(root).Spent, Is.True);
        }

        [Test]
        public void SimultaneousMinesLeaveTimeToReachTheOpenSideAtFocusSpeed()
        {
            StartPattern(SpecialKind.Mines, mines: MineMode.Simultaneous);
            var attack = manager.GetComponentData<BossSpecial>(root);
            foreach (var x in new[] { -4.25f, -2.85f, 0f, 2.85f, 4.25f })
            {
                foreach (var y in new[] { -7.75f, -4f, 0f, 4f, 7.75f })
                {
                    attack.Target = new float2(x, y);
                    var centre = attack.MineCentre(0);
                    // Near a wall, turn toward the gap between the second pair instead.
                    var direction = math.abs(y) > 6f ? -math.sign(y) : y <= 0f ? -1f : 1f;
                    var lane = math.abs(x) > 4f ? x : centre.x;
                    var escape = new float2(lane, centre.y + direction * 1.65f);
                    var path = escape - attack.Target;
                    var distance = (attack.Tuning.Warning - 0.15f) * 3.5f;
                    Assert.That(math.length(path), Is.LessThan(distance));
                    Assert.That(attack.Touches(escape, 0.18f, attack.Tuning.Warning), Is.False, $"Target {attack.Target}");
                }
            }
        }

        [Test]
        public void SequentialBlastsFireOncePerMineAndStopAfterContact()
        {
            var ship = StartPattern(SpecialKind.Mines);
            var attack = manager.GetComponentData<BossSpecial>(root);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(attack.MineCentre(1), 0f)));
            var blasts = 0;
            for (var i = 0; i < 200; i++)
            {
                Tick<BossMotionSystem>();
                Tick<CollisionSystem>();
                Tick<BossPulseSystem>();
                var burst = manager.GetComponentData<MineBurst>(root);
                if (burst.Centres.Length > 0 && burst.Age == 0f)
                {
                    Assert.That(burst.Centres.Length, Is.EqualTo(1));
                    Assert.That(burst.Centres[0], Is.EqualTo(attack.MineCentre(blasts)));
                    blasts++;
                }
            }

            Assert.That(blasts, Is.EqualTo(2));
            Assert.That(HealthOf(ship), Is.EqualTo(2));
        }

        [Test]
        public void ShootingThePodOnReleasePreventsTheWholeBlast()
        {
            var field = AddGrid(0f);
            StartPattern(SpecialKind.Mines, mines: MineMode.Simultaneous);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = -0.005f;
            manager.SetComponentData(root, attack);
            Tick<BossMotionSystem>();
            Shoot(attack.Mounts[0].Part, 1000);
            Tick<BossPulseSystem>();
            Tick<GridSystem>();
            Assert.That(manager.GetComponentData<MineBurst>(root).Centres.Length, Is.Zero);
            Assert.That(OffsetAt(field, attack.Target + new float2(0f, -1f)), Is.EqualTo(float2.zero));
        }

        private float2 OffsetAt(Entity field, float2 point)
        {
            return manager.GetBuffer<GridDisplacement>(field)[Nearest(field, point)].Value;
        }

        private static float MinimumArea(Grid grid, DynamicBuffer<GridDisplacement> offsets)
        {
            var min = float.MaxValue;
            for (var i = 0; i < grid.Count - grid.Columns; i++)
            {
                if ((i + 1) % grid.Columns == 0)
                {
                    continue;
                }

                var a = grid.Rest(i) + offsets[i].Value;
                var b = grid.Rest(i + 1) + offsets[i + 1].Value;
                var c = grid.Rest(i + grid.Columns) + offsets[i + grid.Columns].Value;
                var d = grid.Rest(i + grid.Columns + 1) + offsets[i + grid.Columns + 1].Value;
                min = math.min(min, math.determinant(new float2x2(b - a, c - a)));
                min = math.min(min, math.determinant(new float2x2(d - c, d - b)));
            }

            return min;
        }
    }
}
