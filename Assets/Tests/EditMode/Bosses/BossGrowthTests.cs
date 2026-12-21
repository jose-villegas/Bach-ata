using System.Collections.Generic;
using BachAta.Bosses;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Bosses
{
    internal partial class BossGeneratorTests
    {
        [TestCase(BossGoal.Core)]
        [TestCase(BossGoal.Dismantle)]
        public void MajorsGrowFourPairsIncludingTwoBroodPodsAcrossSeeds(BossGoal goal)
        {
            var fallback = 0;
            for (uint seed = 1; seed <= 512; seed++)
            {
                var body = BossGenerator.Build(seed, goal, Field, Settings, joints, true);
                if (body.Fallback)
                {
                    fallback++;
                    continue;
                }

                var pods = 0;
                var modules = 0;
                foreach (var joint in joints)
                {
                    pods += joint.Role == BossRole.Brood ? 1 : 0;
                    modules += joint.Role != BossRole.Frame ? 1 : 0;
                }

                Assert.That(pods, Is.EqualTo(2), $"seed {seed}");
                Assert.That(modules, Is.EqualTo(goal == BossGoal.Core ? 9 : 8), $"seed {seed}");
            }

            TestContext.WriteLine($"{fallback} fallbacks in 512 major bosses");
            Assert.That(fallback, Is.LessThan(6));
        }

        [Test]
        public void RejectedTreesLeaveOnlyThreePlainPairs()
        {
            var settings = Settings;
            settings.Core.Radius = 500f;
            var fallback = BossGenerator.Build(24, BossGoal.Core, Field, settings, joints);
            Assert.That(fallback.Fallback, Is.True);
            Assert.That(joints.Length, Is.EqualTo(13));
            for (var i = 0; i < joints.Length; i++)
            {
                Assert.That(joints[i].Trait, Is.EqualTo(BossTrait.Branch));
                Assert.That(joints[i].Brace, Is.EqualTo(-1));
                Assert.That(joints[i].Parent, Is.LessThan(i));
            }
        }

        [Test]
        public void ZeroWeightsLeaveOrdinaryBranchesAndRaisingOneWeightFavoursThatTrait()
        {
            var settings = Settings;
            var neutral = 0;
            var biased = 0;
            var mixed = 0;
            for (uint seed = 1; seed <= 128; seed++)
            {
                settings.Bias = default;
                BossGenerator.Build(seed, BossGoal.Core, Field, settings, joints);
                Assert.That(Traits(), Is.EqualTo(BossTrait.Branch));
                settings.Bias = Settings.Bias;
                BossGenerator.Build(seed, BossGoal.Core, Field, settings, joints);
                neutral += (Traits() & BossTrait.Spider) != 0 ? 1 : 0;
                settings.Bias.Spider = 8f;
                BossGenerator.Build(seed, BossGoal.Core, Field, settings, joints);
                var traits = Traits();
                biased += (traits & BossTrait.Spider) != 0 ? 1 : 0;
                mixed += (traits & BossTrait.Spider) != 0 && (traits & ~(BossTrait.Branch | BossTrait.Spider)) != 0 ? 1 : 0;
            }

            Assert.That(biased, Is.GreaterThan(neutral + 24));
            Assert.That(mixed, Is.Positive);
        }

        [Test]
        public void EnablingOnlyWingsAndLegsProducesHybridsWithoutAnyOtherTraits()
        {
            var settings = Settings;
            settings.Bias = new BossBias { Wing = 1, Spider = 1 };
            const BossTrait both = BossTrait.Wing | BossTrait.Spider;
            var mixed = 0;
            for (uint seed = 1; seed <= 128; seed++)
            {
                BossGenerator.Build(seed, BossGoal.Core, Field, settings, joints);
                var traits = Traits() & ~BossTrait.Branch;
                Assert.That((int)(traits & ~both), Is.Zero);
                mixed += traits == both ? 1 : 0;
            }

            Assert.That(mixed, Is.InRange(10, 118));
        }

        [Test]
        public void VariesTheBranchingGraphWithoutCountingColorsOrDimensions()
        {
            var trees = new HashSet<string>();
            var mounts = new HashSet<string>();
            var counts = new HashSet<int>();
            var combinations = new HashSet<BossTrait>();
            var seen = (BossTrait)0;
            var hybrids = 0;
            var broods = new int[3];
            var grown = 0;
            for (uint seed = 1; seed <= 256; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, Settings, joints);
                if (body.Fallback)
                {
                    continue;
                }

                grown++;
                var traits = Traits() & ~BossTrait.Branch;
                seen |= traits;
                combinations.Add(traits);
                hybrids += math.countbits((uint)traits) > 1 ? 1 : 0;
                var pods = 0;
                var modules = 0;
                foreach (var joint in joints)
                {
                    pods += joint.Role == BossRole.Brood ? 1 : 0;
                    modules += joint.Role == BossRole.Frame ? 0 : 1;
                }

                Assert.That(pods, Is.InRange(0, 2));
                broods[pods]++;
                counts.Add(modules);
                trees.Add(Tree(0, false));
                mounts.Add(Tree(0, true));
                Assert.That(joints.Length, Is.LessThan(96));
            }

            TestContext.WriteLine($"{grown} generated; {trees.Count} distinct branching graphs across 256 seeds");
            TestContext.WriteLine($"{mounts.Count} distinct branching graphs after pruning limbs without modules");
            TestContext.WriteLine($"{hybrids} hybrids; {combinations.Count} distinct trait sets; pod counts {string.Join(", ", broods)}");
            Assert.That(math.countbits((uint)seen), Is.EqualTo(8));
            Assert.That(combinations.Count, Is.GreaterThan(50));
            Assert.That(hybrids, Is.InRange(128, 255));
            Assert.That(grown, Is.GreaterThanOrEqualTo(250));
            Assert.That(trees.Count, Is.GreaterThan(80));
            Assert.That(mounts.Count, Is.GreaterThan(24));
            Assert.That(broods, Has.All.GreaterThanOrEqualTo(25), "The clearance filter must preserve all three layouts");
            CollectionAssert.AreEquivalent(new[] { 7, 8, 9 }, counts);
        }

        [Test]
        public void SwitchingObjectivesAndRestoringGunsKeepsEveryGrownLink()
        {
            var settings = Settings;
            var guns = settings;
            guns.Swarm.Limit = 0;
            for (uint seed = 1; seed <= 96; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, settings, joints);
                var core = joints.AsNativeArray().ToArray();
                var other = BossGenerator.Build(seed, BossGoal.Dismantle, Field, guns, joints);
                Assert.That(other.Fallback, Is.EqualTo(body.Fallback));
                Assert.That(joints.Length, Is.EqualTo(core.Length));
                var guards = 0;
                var drives = 0;
                for (var i = 0; i < core.Length; i++)
                {
                    var expected = core[i];
                    guards += expected.Role == BossRole.Projector ? 1 : 0;
                    drives += expected.Role == BossRole.Drive ? 1 : 0;
                    if (expected.Role == BossRole.Brood)
                    {
                        Assert.That(joints[i].Role, Is.EqualTo(BossRole.Fan).Or.EqualTo(BossRole.Spiral));
                        expected.Role = joints[i].Role;
                    }

                    expected.Role = expected.Role switch
                    {
                        BossRole.Core => BossRole.Frame,
                        BossRole.Projector => BossRole.Aimed,
                        _ => expected.Role,
                    };
                    Assert.That(joints[i], Is.EqualTo(expected), $"seed {seed}, joint {i}");
                }

                Assert.That(guards, Is.EqualTo(2));
                Assert.That(drives, Is.EqualTo(2));
            }
        }

        [Test]
        public void GeneratedCreaturesMirrorSideBranchesAndExposeEverySocket()
        {
            for (uint seed = 1; seed <= 512; seed++)
            {
                var body = BossGenerator.Build(seed, BossGoal.Core, Field, Settings, joints);

                var first = 1;
                while (joints[first].Offset.x == 0f)
                {
                    first++;
                }

                var half = (joints.Length - first) / 2;
                var visible = new int[joints.Length];
                for (var frame = 0; frame < 60; frame++)
                {
                    body.Phase = (frame + 0.5f) / 60f;
                    body.Pose(joints);
                    for (var i = 0; i < joints.Length; i++)
                    {
                        if (joints[i].Role != BossRole.Frame && HasFiringLane(i, body.Scale))
                        {
                            visible[i]++;
                        }
                    }
                }

                for (var i = 0; i < joints.Length; i++)
                {
                    if (joints[i].Role != BossRole.Frame)
                    {
                        var rear = i > 0 && i < first;
                        Assert.That(visible[i], Is.GreaterThanOrEqualTo(rear ? 12 : 2), $"seed {seed}, joint {i}");
                    }

                    if (i >= first + half)
                    {
                        var a = joints[i - half];
                        var b = joints[i];
                        Assert.That(a.Role, Is.EqualTo(b.Role));
                        Assert.That(a.Trait, Is.EqualTo(b.Trait));
                        Assert.That(b.Offset, Is.EqualTo(new float2(-a.Offset.x, a.Offset.y)));
                        Assert.That(b.Parent, Is.EqualTo(a.Parent >= first ? a.Parent + half : a.Parent));
                        Assert.That(b.Brace, Is.EqualTo(a.Brace >= first ? a.Brace + half : a.Brace));
                        Assert.That(b.StepGroup, Is.EqualTo(-a.StepGroup));
                        // Alternating feet have mirrored rest geometry but opposite phases.
                        if (a.Trait == BossTrait.Spider)
                        {
                            continue;
                        }

                        var reflected = 2f * joints[0].Position.x - a.Position.x;
                        Assert.That(math.distance(b.Position, new float2(reflected, a.Position.y)), Is.LessThan(1e-5f));
                    }
                }
            }
        }

        private BossTrait Traits()
        {
            var traits = (BossTrait)0;
            foreach (var joint in joints)
            {
                traits |= joint.Trait;
            }

            return traits;
        }

        // Ignore child order and collapse unbranched chains. Adding a segment alone is not a new body plan.
        private string Tree(int parent, bool mountsOnly)
        {
            var children = new List<string>();
            for (var i = parent + 1; i < joints.Length; i++)
            {
                if (joints[i].Parent == parent)
                {
                    var branch = Tree(i, mountsOnly);
                    if (branch.Length > 0)
                    {
                        children.Add(branch);
                    }
                }
            }

            if (mountsOnly && children.Count == 0 && joints[parent].Role == BossRole.Frame)
            {
                return "";
            }

            if (children.Count == 1)
            {
                return children[0];
            }

            children.Sort(System.StringComparer.Ordinal);
            return "(" + string.Concat(children) + ")";
        }
    }
}
