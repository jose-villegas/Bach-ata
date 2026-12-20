using BachAta.Bosses;
using BachAta.Enemies;
using BachAta.Rendering;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Tests.Bosses
{
    internal class BossGeneratorTests
    {
        private static readonly float2 Field = new(4.5f, 8f);
        private static readonly BossSettings Settings = EnemySpawnerAuthoring.DefaultBoss;
        private World world;
        private DynamicBuffer<BossJoint> joints;

        [SetUp]
        public void SetUp()
        {
            world = new World("BossGeneratorTest");
            joints = world.EntityManager.AddBuffer<BossJoint>(world.EntityManager.CreateEntity());
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
        }

        [Test]
        public void ChangingGoalKeepsTheSkeletonAndTradesDefenseForAimedFire()
        {
            var families = 0;
            for (uint seed = 1; seed <= 120; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, Settings, joints);
                families |= 1 << (int)body.Family;
                var core = joints.AsNativeArray().ToArray();
                BossGenerator.Build(seed, BossGoal.Dismantle, Field, Settings, joints);
                Assert.That(joints.Length, Is.EqualTo(core.Length));
                Assert.That(core[0].Role, Is.EqualTo(BossRole.Core));
                Assert.That(joints[0].Role, Is.EqualTo(BossRole.Frame));
                var guards = 0;
                for (var i = 1; i < core.Length; i++)
                {
                    var joint = joints[i];
                    Assert.That(joint.Parent, Is.InRange(0, i - 1));
                    Assert.That(joints[joint.Parent].Role, Is.EqualTo(BossRole.Frame));
                    Assert.That(joint.Parent, Is.EqualTo(core[i].Parent));
                    if (joint.Brace >= 0)
                    {
                        Assert.That(joints[joint.Brace].Role, Is.EqualTo(BossRole.Frame));
                        Assert.That(joint.Brace, Is.Not.EqualTo(i));
                    }

                    Assert.That(joint.Position, Is.EqualTo(core[i].Position));
                    if (core[i].Role == BossRole.Projector)
                    {
                        guards++;
                        Assert.That(joint.Role, Is.EqualTo(BossRole.Aimed));
                    }
                    else
                    {
                        Assert.That(joint.Role, Is.EqualTo(core[i].Role));
                    }
                }

                Assert.That(guards, Is.EqualTo(2));
            }

            Assert.That(families, Is.EqualTo(63));
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void MovingFramesKeepTheirLinkLengthsAndLeaveSpaceForEveryTarget(BossGoal goal)
        {
            var closest = float.MaxValue;
            var worst = "";
            for (uint seed = 1; seed <= 2400; seed++)
            {
                var body = BossGenerator.Build(seed, goal, Field, Settings, joints);
                for (var frame = 0; frame < 60; frame++)
                {
                    body.Phase = frame / 60f;
                    body.Pose(joints);
                    for (var i = 0; i < joints.Length; i++)
                    {
                        var joint = joints[i];
                        var radius = Settings.Module(joint.Role).Radius * body.Scale;
                        if (!math.all(math.abs(joint.Position) + radius < Field) || joint.Position.y - radius < 0)
                        {
                            Assert.Fail($"Off field: {seed}, {frame}, {i}, {joint.Position}");
                        }

                        if (i > 0 && math.abs(math.distance(joint.Position, joints[joint.Parent].Position) - math.length(joint.Offset) * body.Scale) > 0.00001f)
                        {
                            Assert.Fail($"Detached link: {seed}, {frame}, {i}");
                        }

                        if (joint.Role == BossRole.Frame)
                        {
                            continue;
                        }

                        for (var j = 0; j < i; j++)
                        {
                            var other = joints[j];
                            var gap = math.distance(joint.Position, other.Position) - radius - Settings.Module(other.Role).Radius * body.Scale;
                            if (other.Role != BossRole.Frame && gap < closest)
                            {
                                closest = gap;
                                worst = $"{body.Family} seed {seed} frame {frame}: {i} {joint.Role} and {j} {other.Role}";
                            }
                        }
                    }
                }
            }

            Assert.That(closest, Is.Positive, worst);
        }

        [Test]
        public void OpenCoreHasAnUnscreenedFiringLaneEvenBeforeAnyGunDies()
        {
            const int frames = 120;
            var firstOpen = (int)math.ceil(frames * (1f - Settings.OpenFraction.x));
            for (uint seed = 1; seed <= 2400; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, Settings, joints);
                var openFrames = 0;
                for (var frame = firstOpen; frame < frames; frame++)
                {
                    body.Phase = frame / (float)frames;
                    body.Pose(joints);
                    var centre = joints[0].Position;
                    var clear = true;
                    for (var i = 1; i < joints.Length; i++)
                    {
                        var joint = joints[i];
                        var reach = Settings.Module(joint.Role).Radius * body.Scale + 0.15f;
                        if (joint.Role != BossRole.Frame && joint.Position.y < centre.y && math.abs(joint.Position.x - centre.x) < reach)
                        {
                            clear = false;
                            break;
                        }
                    }

                    openFrames += clear ? 1 : 0;
                }

                Assert.That(openFrames, Is.Positive, $"{body.Family} seed {seed}");
            }
        }

        [Test]
        public void RoleOutlinesAreClosedNormalizedAndStableAcrossRepeatedBuilds()
        {
            for (var role = BossRole.Core; role <= BossRole.Aimed; role++)
            {
                var module = Settings.Module(role);
                for (uint seed = 1; seed <= 80; seed++)
                {
                    var outline = new BossOutline(seed, module);
                    Assert.That(outline.Order, Is.InRange(module.Symmetry.x, module.Symmetry.y));
                    Assert.That(outline.Radius(0f), Is.EqualTo(outline.Radius(2 * math.PI)).Within(0.001f));
                    Assert.That(outline.Radius(1f), Is.EqualTo(new BossOutline(seed, module).Radius(1f)));
                    var peak = 0f;
                    for (var k = 0; k < outline.Order * 8; k++)
                    {
                        var r = outline.Radius(k * math.PI / (4 * outline.Order));
                        if (!(r > 0f && r <= 1.001f))
                        {
                            Assert.Fail($"{role} seed {seed}: radius {r}");
                        }

                        peak = math.max(peak, r);
                    }

                    Assert.That(peak, Is.EqualTo(1f).Within(0.001f));
                }
            }
        }
    }
}
