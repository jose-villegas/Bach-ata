using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Rendering;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [TestCase(59)]
        [TestCase(120)]
        public void HeartbeatPeaksOncePerBeatEvenAcrossOrbitWrap(int steps)
        {
            var tuning = EnemySpawnerAuthoring.DefaultBoss.Heartbeat;
            var peaks = 0;
            var previous = 0f;
            for (var i = 1; i <= 2 * steps; i++)
            {
                var phase = math.frac((float)i / steps);
                var beat = new CoreBeat(previous, phase, tuning);
                Assert.That(beat.Scale, Is.InRange(1f, 1f + tuning.Expansion));
                if (beat.Peak)
                {
                    peaks++;
                    Assert.That(beat.Scale, Is.GreaterThan(1.15f));
                }

                previous = phase;
            }

            Assert.That(peaks, Is.EqualTo(2 * tuning.BeatsPerOrbit));
            Assert.That(new CoreBeat(.99f, 0f, tuning).Scale, Is.EqualTo(1f));
        }

        [Test]
        public void CoreRingsStayNestedInRadiusAndCounterRotateWithTheNearRimLit()
        {
            var previous = 2f;
            for (var i = 0; i < BossCoreRing.Count; i++)
            {
                var start = new BossCoreRing(i, 1f, 0f);
                var turned = new BossCoreRing(i, 1f, .125f);
                Assert.That(start.Size.x, Is.LessThan(previous));
                Assert.That(start.Size.y, Is.Positive.And.LessThan(start.Size.x));
                Assert.That(turned.Size.y, Is.Not.EqualTo(start.Size.y));
                Assert.That(turned.Degrees > start.Degrees, Is.EqualTo(i != 1));
                previous = start.Size.x;
            }

            var near = BossCoreRing.Paint(new float2(0f, -1f));
            var far = BossCoreRing.Paint(new float2(0f, 1f));
            Assert.That(near.a, Is.EqualTo(255));
            Assert.That(far.a, Is.EqualTo(255));
            Assert.That(near.g, Is.GreaterThan(far.g));
            Assert.That(BossCoreRing.Paint(new float2(.5f, 0f)).a, Is.Zero);
        }

        [Test]
        public void EachBeatStampsTheRotatedCoreAtFullSizeWithoutChangingItsCollider()
        {
            Start(BossGoal.Core);
            var effects = manager.CreateEntity(typeof(ScreenShake));
            manager.AddBuffer<ScarLoop>(effects);
            var settings = EnemySpawnerAuthoring.DefaultBoss;
            var core = Part(BossRole.Core);
            var radius = manager.GetComponentData<CircleCollider>(core).Radius;
            var field = AddGrid(.6f);
            var shape = new BossOutline(bodies.GetSingleton<BossBody>().Seed, settings.Core);
            var peaks = 0;
            for (var i = 0; i < 360; i++)
            {
                Tick<BossMotionSystem>();
                Tick<GridSystem>();
                var body = bodies.GetSingleton<BossBody>();
                var scars = manager.GetBuffer<ScarLoop>(effects);
                Assert.That(scars.Length, Is.EqualTo(body.Heartbeat.Peak ? 1 : 0));
                if (scars.Length == 0)
                {
                    continue;
                }

                peaks++;
                var centre = manager.GetBuffer<BossJoint>(root)[0].Position;
                Assert.That(manager.GetComponentData<CircleCollider>(core).Radius, Is.EqualTo(radius));
                Assert.That(scars[0].Tint, Is.EqualTo(settings.Core.Tint));
                Assert.That(scars[0].Life, Is.EqualTo(settings.Heartbeat.ScarLife));
                Assert.That(scars[0].Points.Length, Is.EqualTo(48));
                foreach (var point in scars[0].Points)
                {
                    var local = math.mul(float2x2.Rotate(-body.CoreAngle), point - centre) / (radius * body.Heartbeat.Scale);
                    Assert.That(shape.Distance(local), Is.Zero.Within(.00001f));
                }

                scars.Clear();
                Assert.That(MinimumArea(manager.GetComponentData<Grid>(field), manager.GetBuffer<GridDisplacement>(field)), Is.Positive);
            }

            Assert.That(peaks, Is.EqualTo(settings.Heartbeat.BeatsPerOrbit));
        }

        [Test]
        public void DestroyingTheCoreAtThePeakPreservesItsOutlineInTheDebris()
        {
            Start(BossGoal.Core);
            SetPhase(.849f);
            var body = bodies.GetSingleton<BossBody>();
            Assert.That(body.Heartbeat.Peak, Is.True);
            Assert.That(body.Shielded, Is.False);
            var core = manager.GetBuffer<BossJoint>(root)[0];
            var radius = manager.GetComponentData<CircleCollider>(core.Part).Radius;
            Shoot(core.Part, 1000);
            using var debris = manager.CreateEntityQuery(typeof(BossDebris));
            var found = 0;
            foreach (var piece in manager.GetBuffer<BossFragment>(debris.GetSingletonEntity()))
            {
                if (piece.Role == BossRole.Core)
                {
                    found++;
                    Assert.That(piece.Position, Is.EqualTo(core.Position));
                    Assert.That(piece.Angle, Is.EqualTo(body.CoreAngle).Within(.00001f));
                    Assert.That(piece.Size, Is.EqualTo(new float2(2f * radius * body.Heartbeat.Scale)));
                }
            }

            Assert.That(found, Is.EqualTo(1));
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void OnlyALiveCoreKicksTheSpringsOutward(BossGoal goal)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Weight.Armor = 0f;
            settings.Weight.Modules = 0f;
            config.SetSingleton(settings);
            Start(goal);
            var field = AddGrid(0f);
            SetPhase(.049f);
            Tick<GridSystem>();
            var centre = manager.GetBuffer<BossJoint>(root)[0].Position;
            var right = Nearest(field, centre + new float2(1f, 0f));
            var speed = manager.GetBuffer<GridVelocity>(field)[right].Value.x;
            if (goal == BossGoal.Core)
            {
                Assert.That(speed, Is.GreaterThan(1f));
                Tick<BossMotionSystem>();
                Tick<GridSystem>();
                Assert.That(manager.GetBuffer<GridVelocity>(field)[right].Value.x, Is.LessThan(speed));
            }
            else
            {
                Assert.That(speed, Is.Zero);
                Assert.That(bodies.GetSingleton<BossBody>().Heartbeat.Scale, Is.EqualTo(1f));
            }
        }

        [Test]
        public void ABeatingCoreCanDiveWithoutFoldingTheGrid()
        {
            PreparePattern(21);
            var field = AddGrid(.6f);
            var grid = manager.GetComponentData<Grid>(field);
            var sawPeak = false;
            for (var i = 0; i < 180; i++)
            {
                Tick<BossMotionSystem>();
                Tick<BossPulseSystem>();
                Tick<GridSystem>();
                var body = bodies.GetSingleton<BossBody>();
                sawPeak |= body.Heartbeat.Peak && body.RamStep > 0f;
                Assert.That(MinimumArea(grid, manager.GetBuffer<GridDisplacement>(field)), Is.Positive);
            }

            Assert.That(sawPeak, Is.True);
        }
    }
}
