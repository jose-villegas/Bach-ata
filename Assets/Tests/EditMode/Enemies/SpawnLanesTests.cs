using BachAta.Enemies;
using BachAta.Simulation;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Enemies
{
    internal class SpawnLanesTests
    {
        private const float Speed = 3f;
        private static readonly float2 HalfExtents = new(4.5f, 8f);

        private static readonly EnemyEntry Entry = new()
        {
            SideChance = 0f,
            SideChancePerRound = 0.1f,
            MaxSideChance = 0.5f,
            SideHeight = new float2(-0.3f, 0.35f),
            SideAngleRadians = math.radians(new float2(15f, 40f)),
        };

        [TestCase(0, 0f)]
        [TestCase(3, 0.3f)]
        [TestCase(20, 0.5f)]
        public void SideChance_GrowsPerRoundUpToTheCap(int rounds, float expected)
        {
            Assert.That(SpawnLanes.SideChance(Entry, rounds), Is.EqualTo(expected).Within(1e-5f));
        }

        // Round 1 must replay the old spawns: with no flank chance, the same draws as the top lane always made.
        [Test]
        public void Place_NoSideChance_DrawsExactlyLikeTheTopLane()
        {
            var random = Random.CreateFromIndex(1942);
            var expected = random;
            var x = expected.NextFloat(-HalfExtents.x + 1f, HalfExtents.x - 1f);

            SpawnLanes.Place(ref random, Entry, roundsCleared: 0, HalfExtents, Speed, topOnly: false, out var position, out var velocity);

            Assert.That(position, Is.EqualTo(new float2(x, HalfExtents.y + MovementSystem.SpawnOffset)));
            Assert.That(velocity, Is.EqualTo(new float2(0f, -Speed)));
            Assert.That(random.state, Is.EqualTo(expected.state), "no extra draw");
        }

        [Test]
        public void Place_TopOnly_IgnoresTheFlankChance()
        {
            var entry = Entry;
            entry.SideChance = 1f;
            entry.MaxSideChance = 1f;
            var random = Random.CreateFromIndex(7);

            SpawnLanes.Place(ref random, entry, roundsCleared: 5, HalfExtents, Speed, topOnly: true, out var position, out _);

            Assert.That(position.y, Is.EqualTo(HalfExtents.y + MovementSystem.SpawnOffset));
        }

        // Round clearing waits for every enemy to die or leave: a flank path must leave the cull box in bounded time.
        [Test]
        public void Place_Flank_LeavesThePlayfieldWithinBoundedTime()
        {
            var entry = Entry;
            entry.SideChance = 1f;
            entry.MaxSideChance = 1f;
            var random = Random.CreateFromIndex(3);
            var limit = HalfExtents + MovementSystem.CullMargin;
            const float slowestSpeed = 1.2f;

            for (var i = 0; i < 200; i++)
            {
                SpawnLanes.Place(ref random, entry, roundsCleared: 0, HalfExtents, slowestSpeed, topOnly: false, out var position, out var velocity);

                var seconds = 0f;
                while (math.all(math.abs(position) <= limit) && seconds < 30f)
                {
                    position += velocity * 0.1f;
                    seconds += 0.1f;
                }

                Assert.That(seconds, Is.LessThan(30f), "never left");
            }
        }

        // Every flank spawn: just outside a side edge, inside the cull limit, heading inward and down, at the prefab's speed.
        [Test]
        public void Place_Flank_EntersFromASideHeadingInwardAndDown()
        {
            var entry = Entry;
            entry.SideChance = 1f;
            entry.MaxSideChance = 1f;
            var random = Random.CreateFromIndex(11);

            for (var i = 0; i < 200; i++)
            {
                SpawnLanes.Place(ref random, entry, roundsCleared: 0, HalfExtents, Speed, topOnly: false, out var position, out var velocity);

                Assert.That(math.abs(position.x), Is.EqualTo(HalfExtents.x + MovementSystem.SpawnOffset).Within(1e-5f));
                Assert.That(math.all(math.abs(position) <= HalfExtents + MovementSystem.CullMargin), "not culled on entry");
                Assert.That(math.sign(velocity.x), Is.EqualTo(-math.sign(position.x)), "heads inward");
                Assert.That(velocity.y, Is.LessThan(0f), "heads down");
                Assert.That(math.length(velocity), Is.EqualTo(Speed).Within(1e-4f));
            }
        }
    }
}
