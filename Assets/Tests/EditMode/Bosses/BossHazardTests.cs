using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Player;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Tests.Bosses
{
    internal partial class BossEncounterTests
    {
        [TestCase(SpecialKind.ShockRing, BossRole.Projector, 0)]
        [TestCase(SpecialKind.Pincers, BossRole.Drive, 1)]
        [TestCase(SpecialKind.Mines, BossRole.Brood, 0)]
        [TestCase(SpecialKind.Rotor, BossRole.Fan, 0)]
        public void PatternWarnsBeforeContactAndTheVolleyGuardSeesTheSameShape(SpecialKind kind, BossRole role, int index)
        {
            var ship = StartPattern(kind);
            var attack = manager.GetComponentData<BossSpecial>(root);
            Assert.That(manager.GetComponentData<BossPart>(attack.Mounts[0].Part).Role, Is.EqualTo(role));
            attack.Clock = -0.25f;
            var warned = attack.Hazard(index);
            var point = (warned.A + warned.B) * 0.5f;
            Assert.That(warned.Radius, Is.Positive);
            Assert.That(attack.Touches(point, 0.1f), Is.False);
            Assert.That(attack.Touches(point, 0.1f, 0.25f), Is.True);
            var choices = DodgeOptions.Create(point, new float2(5f, 8f), 6f, 3f, 0.1f, 0.1f, 0.5f);
            choices.Exclude(attack);
            Assert.That(choices.Mask & 1u, Is.Zero);
            Assert.That(attack.Touches(point, 0.1f, 5f), Is.False);

            attack.Clock = 0.25f;
            var live = attack.Hazard(index);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3((live.A + live.B) * 0.5f, 0f)));
            manager.SetComponentData(root, attack);
            Tick<CollisionSystem>();
            Tick<CollisionSystem>();
            Assert.That(HealthOf(ship), Is.EqualTo(2));
            Assert.That(manager.GetComponentData<BossSpecial>(root).Spent, Is.True);
        }

        [Test]
        public void DismantleRingUsesAnAimedGunAndSpendingAShieldEndsTheCombination()
        {
            var ship = StartPattern(SpecialKind.ShockRing, goal: BossGoal.Dismantle);
            var ring = manager.GetComponentData<BossSpecial>(root);
            Assert.That(manager.GetComponentData<BossPart>(ring.Mounts[0].Part).Role, Is.EqualTo(BossRole.Aimed));
            ring.Clock = 0.5f;
            manager.SetComponentData(root, ring);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(ring.Hazard(0).A, 0f)));
            manager.AddComponentData(ship, new Shield { Points = 2, Level = 1 });
            Tick<CollisionSystem>();
            Tick<CollisionSystem>();
            Assert.That(manager.GetComponentData<Shield>(ship).Points, Is.EqualTo(1));
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            ring = manager.GetComponentData<BossSpecial>(root);
            ring.Clock = ring.Tuning.SweepTime;
            manager.SetComponentData(root, ring);
            Tick<BossMotionSystem>();
            Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(SpecialKind.None));
        }

        [TestCase(SpecialKind.ShockRing, 0)]
        [TestCase(SpecialKind.Pincers, 1)]
        [TestCase(SpecialKind.Mines, 0)]
        [TestCase(SpecialKind.Rotor, 0)]
        public void BreakingTheMountOnContactRemovesItsHazardBeforeDamage(SpecialKind kind, int index)
        {
            var ship = StartPattern(kind);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = 0.25f;
            var piece = attack.Hazard(index);
            var point = (piece.A + piece.B) * 0.5f;
            Assert.That(attack.Touches(point, 0.1f), Is.True);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(point, 0f)));
            manager.SetComponentData(root, attack);
            Shoot(attack.Mounts[0].Part, 1000);
            var left = manager.GetComponentData<BossSpecial>(root);
            Assert.That(HealthOf(ship), Is.EqualTo(3));
            Assert.That(left.Touches(point, 0.1f), Is.False);
            Assert.That(left.Hazard(index).Radius, Is.Zero);
            if (kind == SpecialKind.Pincers)
            {
                var other = left.Hazard(4);
                Assert.That(left.Touches((other.A + other.B) * 0.5f, 0.1f), Is.True);
            }
            else
            {
                Tick<BossMotionSystem>();
                Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(SpecialKind.None));
            }
        }

        [TestCase(SpecialKind.ShockRing)]
        [TestCase(SpecialKind.Pincers)]
        [TestCase(SpecialKind.Mines)]
        [TestCase(SpecialKind.Rotor)]
        public void WarningPullsTheSpringsAndClearingThePatternLetsThemSettle(SpecialKind kind)
        {
            var field = AddGrid(0f);
            StartPattern(kind);
            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = -0.05f;
            manager.SetComponentData(root, attack);
            Settle(field);
            Assert.That(PeakOffset(field), Is.GreaterThan(manager.GetComponentData<Grid>(field).Spacing));
            attack.Spent = true;
            manager.SetComponentData(root, attack);
            Settle(field);
            Assert.That(PeakOffset(field), Is.LessThan(0.02f));
        }

        [TestCase(SpecialKind.ShockRing, SpecialKind.Rotor)]
        [TestCase(SpecialKind.Pincers, SpecialKind.Mines)]
        public void CombinationSwitchesOwnerRetargetsAndGivesTheFullSecondWarning(SpecialKind kind, SpecialKind next)
        {
            var ship = StartPattern(kind);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var target = new float2(2f, -5f);
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(target, 0f)));
            attack.Clock = attack.Tuning.SweepTime - 0.005f;
            manager.SetComponentData(root, attack);
            Tick<BossMotionSystem>();
            var chained = manager.GetComponentData<BossSpecial>(root);
            Assert.That(chained.Kind, Is.EqualTo(next));
            Assert.That(chained.Target, Is.EqualTo(target));
            Assert.That(chained.Clock, Is.EqualTo(-attack.Tuning.Warning));
            Assert.That(chained.Mounts[0].Part, Is.Not.EqualTo(attack.Mounts[0].Part));
            Assert.That(chained.Active, Is.False);
            Assert.That(manager.GetComponentData<BossArm>(root).Intent, Is.EqualTo(ArmIntent.None));
            chained.Clock = 5f;
            manager.SetComponentData(root, chained);
            Tick<BossMotionSystem>();
            Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(SpecialKind.None));
        }

        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        public void SpentDisabledOrMissingFollowUpRestoresRecovery(bool spent, bool disabled, bool killPod)
        {
            StartPattern(SpecialKind.Pincers, !disabled);
            if (killPod)
            {
                Shoot(Part(BossRole.Brood), 1000);
            }

            var attack = manager.GetComponentData<BossSpecial>(root);
            attack.Clock = attack.Tuning.SweepTime;
            attack.Spent = spent;
            manager.SetComponentData(root, attack);
            Tick<BossMotionSystem>();
            var result = manager.GetComponentData<BossSpecial>(root);
            Assert.That(result.Kind, Is.EqualTo(SpecialKind.None));
            Assert.That(result.Clock, Is.EqualTo(-attack.Tuning.Recovery));
        }

        [Test]
        public void RingLeavesAnOpeningAndTheRotorLeavesItsHubSafe()
        {
            StartPattern(SpecialKind.ShockRing);
            var ring = manager.GetComponentData<BossSpecial>(root);
            var centre = ring.Target + new float2(0f, ring.Tuning.Patterns.PivotDistance);
            for (var i = 0; i < 100; i++)
            {
                ring.Clock = ring.Tuning.SweepTime * i / 100f;
                var a = ring.Hazard(0).A;
                var b = ring.Hazard(ring.Pieces - 1).B;
                var gap = math.normalizesafe(a + b - 2f * centre);
                Assert.That(ring.Touches(centre + gap * math.distance(centre, a), 0.18f), Is.False);
                Assert.That(ring.Touches(a, 0.18f), Is.True);
                var middle = (a + ring.Hazard(0).B) * 0.5f;
                var innerEdge = middle - math.normalize(middle - centre) * (ring.Tuning.BeamRadius - 0.001f);
                Assert.That(ring.Touches(innerEdge, 0f), Is.True);
            }

            ring.Clock = ring.Tuning.SweepTime;
            manager.SetComponentData(root, ring);
            Tick<BossMotionSystem>();
            var rotor = manager.GetComponentData<BossSpecial>(root);
            Assert.That(rotor.Kind, Is.EqualTo(SpecialKind.Rotor));
            rotor.Clock = 0f;
            for (var i = 0; i < 100; i++)
            {
                var ahead = i * rotor.Tuning.SweepTime / 100f;
                Assert.That(rotor.Touches(centre, 0.18f, ahead), Is.False);
                Assert.That(rotor.Touches(rotor.Hazard(0, ahead).A, 0.18f, ahead), Is.True);
            }
        }

        [Test]
        public void MinesWarnAndReleaseSeparatelyWithNoLingeringBlast()
        {
            StartPattern(SpecialKind.Mines);
            var attack = manager.GetComponentData<BossSpecial>(root);
            var tuning = attack.Tuning.Patterns;
            var last = new float2(100f);
            for (var i = 0; i < BossSpecial.MineCount; i++)
            {
                attack.Clock = i * tuning.MineDelay - 0.05f;
                var mine = attack.Hazard(i);
                Assert.That(math.distance(mine.A, last), Is.GreaterThan(tuning.MineRadius));
                Assert.That(attack.Touches(mine.A, 0.1f), Is.False);
                attack.Clock = i * tuning.MineDelay;
                manager.SetComponentData(root, attack);
                Tick<BossPulseSystem>();
                Assert.That(manager.GetBuffer<BossJoint>(root)[attack.Mounts[0].Joint].Pulse.Release, Is.EqualTo(1f));
                Assert.That(attack.Touches(mine.A, 0.1f), Is.True);
                Assert.That(attack.Touches(mine.A, 0.1f, tuning.MineHold + 0.01f), Is.False);
                last = mine.A;
            }
        }

        [TestCase(SpecialKind.ShockRing)]
        [TestCase(SpecialKind.Pincers)]
        [TestCase(SpecialKind.Mines)]
        [TestCase(SpecialKind.Rotor)]
        public void AFocusSpeedEscapeExistsAtTheCentreAndNearBothWalls(SpecialKind kind)
        {
            StartPattern(kind);
            var attack = manager.GetComponentData<BossSpecial>(root);
            foreach (var x in new[] { -4f, 0f, 4f })
            {
                foreach (var y in new[] { -7f, -4f, 0f, 7f })
                {
                    attack.Target = new float2(x, y);
                    var direction = kind == SpecialKind.ShockRing
                        ? new float2(x < 0f ? 1f : -1f, 0f)
                        : new float2(0f, y <= 0f ? 1f : -1f);
                    for (var i = 0; i <= 240; i++)
                    {
                        var seconds = i / 60f;
                        var distance = math.clamp((seconds - 0.15f) * 3.5f, 0f, attack.Tuning.Patterns.PivotDistance);
                        var point = attack.Target + direction * distance;
                        Assert.That(attack.Touches(point, 0.18f, seconds), Is.False);
                    }
                }
            }
        }

        private Entity StartPattern(SpecialKind kind, bool chain = true, BossGoal goal = BossGoal.Core,
            MineMode mines = MineMode.Sequential)
        {
            using var config = manager.CreateEntityQuery(typeof(BossSettings));
            var settings = config.GetSingleton<BossSettings>();
            settings.Routes.FirstMove = 30f;
            settings.Weight.Modules = 0f;
            settings.Weight.Armor = 0f;
            settings.Weight.SettleSeconds = 0f;
            settings.Specials.FirstMove = 0f;
            settings.Specials.Patterns.Opening = kind;
            settings.Specials.Patterns.Chain = chain;
            settings.Specials.Patterns.MineMode = mines;
            config.SetSingleton(settings);
            Start(goal, 20);
            var ship = manager.CreateEntity(typeof(PlayerTag), typeof(LocalTransform), typeof(CircleCollider), typeof(Health));
            manager.SetComponentData(ship, LocalTransform.FromPosition(new float3(0f, -4f, 0f)));
            manager.SetComponentData(ship, new CircleCollider { Radius = 0.1f });
            manager.SetComponentData(ship, new Health { Value = 3 });
            Tick<BossMotionSystem>();
            Assert.That(manager.GetComponentData<BossSpecial>(root).Kind, Is.EqualTo(kind));
            return ship;
        }

        private float PeakOffset(Entity field)
        {
            var peak = 0f;
            foreach (var displacement in manager.GetBuffer<GridDisplacement>(field))
            {
                peak = math.max(peak, math.length(displacement.Value));
            }

            return peak;
        }
    }
}
