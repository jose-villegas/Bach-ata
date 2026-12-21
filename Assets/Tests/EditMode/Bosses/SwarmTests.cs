using BachAta.Bosses;
using BachAta.Enemies;
using BachAta.Rendering;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Tests.Bosses
{
    internal class SwarmTests
    {
        private static readonly BossSettings Settings = EnemySpawnerAuthoring.DefaultBoss;

        [Test]
        public void TwoBeatsThenARestAndNoBankedHatchesWhenFull()
        {
            var settings = Settings.Swarm;
            var brood = new BossBrood { Timer = settings.FirstBeat };
            const float lead = 0.1f;
            Assert.That(brood.Advance(settings, settings.FirstBeat - lead, 0), Is.Zero);
            Assert.That(brood.Charge, Is.GreaterThan(0.5f));
            Assert.That(brood.Advance(settings, lead + 0.001f, 0), Is.EqualTo(settings.Count));
            Assert.That(brood.Timer, Is.EqualTo(settings.EchoDelay - 0.001f).Within(1e-5f));
            Assert.That(brood.Advance(settings, settings.EchoDelay, settings.Limit - 1), Is.EqualTo(1));
            Assert.That(brood.Advance(settings, settings.Period - settings.EchoDelay - lead, 0), Is.Zero);
            Assert.That(brood.Advance(settings, lead, settings.Limit), Is.Zero);
            Assert.That(brood.Advance(settings, 0.01f, 0), Is.Zero);
            Assert.That(brood.Advance(settings, settings.EchoDelay, 0), Is.EqualTo(settings.Count));
            Assert.That(brood.Beat, Is.EqualTo(4));
            settings.Limit = settings.Count = int.MaxValue;
            Assert.That(brood.Advance(settings, brood.Timer, 1), Is.EqualTo(BossBrood.MaxActive - 1));
        }

        [Test]
        public void NeighboursSeparateAlignAndRegroupWithoutIgnoringTheShip()
        {
            var settings = Settings.Swarm;
            var self = new Boid { Entity = new Entity { Index = 1 } };
            var neighbour = new Boid { Entity = new Entity { Index = 2 } };
            using var flock = new NativeList<Boid>(2, Allocator.Temp);
            flock.Add(self);
            var target = new float2(0, -5);
            Assert.That(self.Steer(settings, flock, target, 1f), Is.EqualTo(new float2(0, -settings.Speed)));
            neighbour.Position = new float2(0.1f, 0f);
            flock.Add(neighbour);
            var avoid = self.Steer(settings, flock, target, 1f);
            Assert.That(avoid.x, Is.Negative);
            Assert.That(avoid.y, Is.Negative);
            neighbour.Position = new float2((settings.Sight + settings.Spacing) * 0.5f, 0f);
            flock.ElementAt(1) = neighbour;
            Assert.That(self.Steer(settings, flock, target, 1f).x, Is.Positive);
            neighbour.Position = new float2(0f, settings.Spacing + 0.01f);
            neighbour.Velocity = new float2(-settings.Speed, 0f);
            flock.ElementAt(1) = neighbour;
            Assert.That(self.Steer(settings, flock, target, 1f).x, Is.Negative);
            neighbour.Position = new float2(settings.Sight + 1f, 0f);
            flock.ElementAt(1) = neighbour;
            Assert.That(self.Steer(settings, flock, target, 1f).x, Is.Zero);
        }

        [Test]
        public void CoincidentBoidsSplitAndTurnAtBoundedAcceleration()
        {
            var settings = Settings.Swarm;
            var a = new Boid { Entity = new Entity { Index = 1 } };
            var b = new Boid { Entity = new Entity { Index = 2 } };
            using var flock = new NativeList<Boid>(2, Allocator.Temp);
            flock.Add(a);
            flock.Add(b);
            const float dt = 1f / 60f;
            var left = a.Steer(settings, flock, float2.zero, dt);
            var right = b.Steer(settings, flock, float2.zero, dt);
            Assert.That(left.x * right.x, Is.Negative);
            Assert.That(math.length(left), Is.EqualTo(settings.Acceleration * dt).Within(1e-5f));
            Assert.That(left, Is.EqualTo(-right));
        }

        [Test]
        public void OffspringInheritThePodLobesWithoutTheAttachment()
        {
            var orders = 0;
            for (uint seed = 1; seed <= 120; seed++)
            {
                var pod = new BossOutline(seed, Settings.Brood);
                var child = pod.Offspring();
                orders |= 1 << child.Order;
                Assert.That(child.Order, Is.EqualTo(pod.Order));
                Assert.That(child.Paint(0f).a, Is.Zero);
                Assert.That(child.Distance(new float2(-1.3f, 0f)), Is.Positive);
                for (var i = 0; i < 32; i++)
                {
                    var angle = i * (math.PI / 16f);
                    Assert.That(child.Radius(angle), Is.EqualTo(pod.Radius(angle)));
                    Assert.That(child.Paint(new float2(math.cos(angle), math.sin(angle)) * BossOutline.Padding).a, Is.LessThan(10));
                }
            }

            Assert.That(math.countbits(orders), Is.GreaterThan(1));
        }
    }
}
