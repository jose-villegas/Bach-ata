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
        private DynamicBuffer<BossPlate> plates;

        [SetUp]
        public void SetUp()
        {
            world = new World("BossGeneratorTest");
            var root = world.EntityManager.CreateEntity(typeof(BossJoint), typeof(BossPlate));
            joints = world.EntityManager.GetBuffer<BossJoint>(root);
            plates = world.EntityManager.GetBuffer<BossPlate>(root);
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
                var pods = 0;
                for (var i = 1; i < core.Length; i++)
                {
                    var joint = joints[i];
                    pods += joint.Role == BossRole.Brood ? 1 : 0;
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
                if (body.Family == BossFamily.Comet)
                {
                    Assert.That(pods, Is.EqualTo(1));
                }
                else
                {
                    Assert.That(pods, Is.Zero.Or.EqualTo(2));
                }
            }

            Assert.That(families, Is.EqualTo(63));
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void BroodUsesACompletePairOrTheCometTailWithoutChangingTheFrame(BossGoal goal)
        {
            var gunsOnly = Settings;
            gunsOnly.Swarm.Count = 0;
            var brood = Settings;
            brood.Swarm.PairChance = 1f;
            for (uint seed = 1; seed <= 120; seed++)
            {
                var original = BossGenerator.Build(seed, goal, Field, gunsOnly, joints);
                original.Phase = 0.37f;
                original.Pose(joints);
                var expected = joints.AsNativeArray().ToArray();
                var body = BossGenerator.Build(seed, goal, Field, brood, joints);
                body.Phase = original.Phase;
                body.Pose(joints);
                Assert.That(joints.Length, Is.EqualTo(expected.Length), $"seed {seed}");
                var pods = 0;
                var replaced = BossRole.Frame;
                for (var i = 0; i < joints.Length; i++)
                {
                    var joint = joints[i];
                    if (joint.Role == BossRole.Brood)
                    {
                        Assert.That(expected[i].Role, Is.EqualTo(BossRole.Fan).Or.EqualTo(BossRole.Spiral));
                        Assert.That(joint.Parent, Is.Positive);
                        if (pods > 0)
                        {
                            Assert.That(expected[i].Role, Is.EqualTo(replaced));
                        }

                        replaced = expected[i].Role;
                        expected[i].Role = BossRole.Brood;
                        pods++;
                    }

                    Assert.That(joint, Is.EqualTo(expected[i]), $"seed {seed}, joint {i}");
                }

                Assert.That(pods, Is.EqualTo(body.Family == BossFamily.Comet ? 1 : 2));
            }
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void MovingFramesKeepTheirLinkLengthsAndLeaveSpaceForEveryTarget(BossGoal goal)
        {
            var brood = Settings;
            brood.Swarm.PairChance = 1f;
            var closest = float.MaxValue;
            var worst = "";
            for (uint seed = 1; seed <= 2400; seed++)
            {
                var body = BossGenerator.Build(seed, goal, Field, brood, joints);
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
            var brood = Settings;
            brood.Swarm.PairChance = 1f;
            const int frames = 120;
            var firstOpen = (int)math.ceil(frames * (1f - Settings.OpenFraction.x));
            for (uint seed = 1; seed <= 2400; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, brood, joints);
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
        public void PlatesFollowTheLiveFrameAndRetireWithTheirMount()
        {
            for (uint seed = 1; seed <= 120; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, Settings, joints);
                BossPlateLayout.Build(body, joints, Settings, BossPlating.Default, plates);
                var covered = new bool[joints.Length];
                body.Phase = 0.35f;
                body.Pose(joints);
                foreach (var plate in plates)
                {
                    var joint = joints[plate.To];
                    var span = plate.Pose(joints, body.Scale);
                    var size = span.Size;
                    Assert.That(math.all(math.isfinite(span.Centre)) && math.all(math.isfinite(span.Axis)), Is.True);
                    Assert.That(math.all(math.abs(size) > 0f), Is.True);
                    Assert.That(plate.Visible(joint), Is.EqualTo(joint.Role == BossRole.Frame));
                    joint.Part = new Entity { Index = 1 };
                    Assert.That(plate.Visible(joint), Is.True);
                    if (plate.From == joint.Parent && plate.Kind != PlateKind.Blade)
                    {
                        covered[plate.To] = true;
                        var axis = math.normalize(joint.Position - joints[plate.From].Position);
                        var tip = span.Centre + axis * (0.5f * size.x);
                        var radius = Settings.Module(joint.Role).Radius * body.Scale;
                        Assert.That(math.distance(tip, joint.Position - axis * radius), Is.LessThan(body.Scale * 10f));
                    }
                }

                for (var i = 1; i < covered.Length; i++)
                {
                    Assert.That(covered[i], Is.True, $"missing link on seed {seed}, joint {i}");
                }
            }
        }

        [Test]
        public void PlatesHaveANeonEdgeAndTransparentInteriors()
        {
            for (var kind = PlateKind.Spar; kind <= PlateKind.Arm; kind++)
            {
                for (uint seed = 1; seed <= 120; seed++)
                {
                    var shape = new BossPlateShape(seed, kind, BossPlating.Default.Profile(kind));
                    Assert.That(shape.Paint(0f).a, Is.Zero, $"{kind} seed {seed}");
                    var peak = 0;
                    for (var i = 0; i <= 64; i++)
                    {
                        peak = math.max(peak, shape.Paint(new float2(i / 64f, 0)).a);
                    }

                    Assert.That(peak, Is.GreaterThan(100));
                }
            }
        }

        [Test]
        public void ShellAndBladeContoursVaryBySeedAndRepeatExactly()
        {
            foreach (var kind in new[] { PlateKind.Shell, PlateKind.Blade, PlateKind.Mantle })
            {
                var profile = BossPlating.Default.Profile(kind);
                var point = new float2(0.35f, 0.4f);
                var first = new BossPlateShape(1, kind, profile).Distance(point);
                for (uint i = 2; i < 80; i++)
                {
                    var shape = new BossPlateShape(i, kind, profile);
                    Assert.That(shape.Distance(point), Is.EqualTo(new BossPlateShape(i, kind, profile).Distance(point)));
                    Assert.That(shape.Distance(point), Is.Not.EqualTo(first));
                    Assert.That(shape.Distance(0f), Is.LessThan(1f));
                    Assert.That(shape.Width, Is.InRange(profile.Width.x, profile.Width.y));
                }
            }
        }

        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void WeightedMovesAreRepeatableAndNeverUseDestroyedMounts(BossGoal goal)
        {
            var seen = 0;
            for (uint seed = 1; seed <= 240; seed++)
            {
                var body = BossGenerator.Build(seed, goal, Field, Settings, joints);
                for (var i = 1; i < joints.Length; i++)
                {
                    if (joints[i].Role != BossRole.Frame)
                    {
                        joints.ElementAt(i).Part = new Entity { Index = i };
                    }
                }

                var player = new float2(seed % 2 == 0 ? 4.2f : -4.2f, -7.7f);
                var a = new BossArm();
                var b = new BossArm();
                a.Step(0.02f, body, joints, Settings, player, Field);
                b.Step(0.02f, body, joints, Settings, player, Field);
                Assert.That(a.Intent, Is.EqualTo(b.Intent));
                Assert.That(a.Owner, Is.EqualTo(b.Owner));
                Assert.That(a.Target, Is.EqualTo(b.Target));
                Assert.That(a.Intent, Is.Not.EqualTo(ArmIntent.None));
                Assert.That(joints[a.Owner.Index].Role, Is.Not.EqualTo(BossRole.Brood));
                Assert.That(math.all(math.abs(a.Target) + new float2(0, a.HalfLength) + a.Action.Radius <= Field + 0.001f), Is.True);
                seen |= 1 << (int)a.Intent;
                joints.ElementAt(a.Owner.Index).Part = Entity.Null;
                a.Step(0.02f, body, joints, Settings, player, Field);
                Assert.That(a.Intent, Is.EqualTo(ArmIntent.None));
                a.Step(2f, body, joints, Settings, player, Field);
                Assert.That(a.Owner, Is.Not.EqualTo(b.Owner));
            }

            var expected = (1 << (int)ArmIntent.Strike) | (1 << (int)ArmIntent.Pin);
            Assert.That(seen, Is.EqualTo(goal == BossGoal.Core ? expected | (1 << (int)ArmIntent.Guard) : expected));
        }

        [Test]
        public void TargetContoursLeaveTheGridVisibleAndGrowBackIntoTheSpar()
        {
            for (var role = BossRole.Core; role <= BossRole.Aimed; role++)
            {
                var module = Settings.Module(role);
                for (uint seed = 1; seed <= 120; seed++)
                {
                    var outline = new BossOutline(seed, module);
                    Assert.That(outline.Paint(0f).a, Is.Zero, $"{role} seed {seed}");
                    if (role == BossRole.Core)
                    {
                        continue;
                    }

                    // The blend with the lobe widens the stem by a different amount for each role.
                    const float stemX = -1.25f;
                    var label = $"{role} seed {seed}";
                    Assert.That(outline.Paint(new float2(stemX, 0f)).a, Is.LessThan(32), label);
                    for (var side = -1; side <= 1; side += 2)
                    {
                        var edge = new float2(stemX, 0f);
                        var step = side * module.Neck / 32f;
                        for (var i = 1; i <= 64 && outline.Distance(edge) < 0f; i++)
                        {
                            edge.y = i * step;
                        }

                        Assert.That(outline.Distance(edge), Is.GreaterThanOrEqualTo(0f), label);
                        Assert.That(math.abs(edge.y), Is.InRange(0.5f * module.Neck, 1.6f * module.Neck), label);
                        Assert.That(outline.Paint(edge).a, Is.GreaterThan(150), label);
                        Assert.That(outline.Paint(new float2(-BossOutline.Padding, edge.y)).a, Is.Zero, label);
                    }

                    for (var i = 0; i <= 16; i++)
                    {
                        Assert.That(outline.Distance(new float2(i * stemX / 16f, 0)), Is.Negative, label);
                    }
                }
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
