using LunarDeploy.Effects;
using LunarDeploy.Worms;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace LunarDeploy.Tests.Worms
{
    internal class WormMathTests
    {
        private const float Rim = 1.6f;
        private const float Turns = 1f;

        [Test]
        public void SpiralPoint_WindsOutFromTheCentreToTheRim()
        {
            var end = WormMath.SpiralEnd(Turns);
            Assert.That(math.length(WormMath.SpiralPoint(0f, Rim, Turns, 0f, out _)), Is.EqualTo(0f));
            Assert.That(math.length(WormMath.SpiralPoint(end, Rim, Turns, 0.7f, out _)), Is.EqualTo(Rim).Within(1e-4f));

            var previous = 0f;
            for (var theta = 0.1f; theta <= end; theta += 0.1f)
            {
                var distance = math.length(WormMath.SpiralPoint(theta, Rim, Turns, 0f, out _));
                Assert.That(distance, Is.GreaterThan(previous), $"at {theta}");
                previous = distance;
            }
        }

        [TestCase(0.5f)]
        [TestCase(3f)]
        [TestCase(6f)]
        public void SpiralPoint_HeadingRunsAlongTheSpiral(float theta)
        {
            var here = WormMath.SpiralPoint(theta, Rim, Turns, 0.3f, out var heading);
            var next = WormMath.SpiralPoint(theta + 1e-3f, Rim, Turns, 0.3f, out _);
            var along = math.normalize(next - here);

            Assert.That(math.dot(along, new float2(math.cos(heading), math.sin(heading))), Is.GreaterThan(0.999f));
        }

        [Test]
        public void Links_ShrinkIntoTheHoleInProportion()
        {
            // Equal angle steps: the gap between links goes with their size, so the chain keeps its
            // shape as it winds down (close to the centre the spiral's own curve takes over).
            const float Step = 0.21f;
            var end = WormMath.SpiralEnd(Turns);
            for (var index = 0; index < 18; index++)
            {
                var theta = WormMath.LinkTheta(end, index, Step);
                var gap = math.distance(WormMath.SpiralPoint(theta, Rim, Turns, 0f, out _), WormMath.SpiralPoint(theta - Step, Rim, Turns, 0f, out _));
                var scale = WormMath.LinkScale(theta, Turns, 1f);
                Assert.That(gap / scale, Is.EqualTo(Rim * Step).Within(Rim * Step * 0.2f), $"link {index}");
            }
        }

        [Test]
        public void LinkTheta_LinksBehindTheHeadAreFurtherBackAlongThePath()
        {
            Assert.That(WormMath.LinkTheta(9f, 0, 0.2f), Is.EqualTo(9f), "the head, out past the rim");
            Assert.That(WormMath.LinkTheta(1f, 3, 0.2f), Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(WormMath.LinkTheta(0.3f, 3, 0.2f), Is.LessThan(0f), "not out of the hole yet");
        }

        [TestCase(0f, 1f)]
        [TestCase(2f, 1f)]
        [TestCase(-2.5f, 2f)]
        public void StartSpin_WoundOut_LeavesTheRimFacingTheWayAsked(float exit, float turns)
        {
            var spinRate = math.radians(60f);
            var emergeRate = math.radians(220f);
            var end = WormMath.SpiralEnd(turns);
            var spin = WormMath.StartSpin(exit, turns, spinRate, emergeRate) + WormMath.SpinFor(end, spinRate, emergeRate);

            WormMath.SpiralPoint(end, 1.6f, turns, spin, out var heading);

            Assert.That(math.cos(heading - exit), Is.EqualTo(1f).Within(1e-4f));
        }

        [Test]
        public void TrailPoint_BetweenPoints_AndAlongTheirWay()
        {
            using var trail = new NativeArray<WormTrail>(new[]
            {
                new WormTrail { Position = new float2(0f, 0f), Distance = 1f },
                new WormTrail { Position = new float2(1f, 0f), Distance = 2f },
                new WormTrail { Position = new float2(1f, 2f), Distance = 4f },
            }, Allocator.Temp);

            Assert.That(WormMath.TrailPoint(trail, 1.5f, out var heading), Is.EqualTo(new float2(0.5f, 0f)));
            Assert.That(heading, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(WormMath.TrailPoint(trail, 3f, out heading), Is.EqualTo(new float2(1f, 1f)));
            Assert.That(heading, Is.EqualTo(math.PI / 2f).Within(1e-5f));
            Assert.That(WormMath.TrailPoint(trail, 0f, out _), Is.EqualTo(new float2(0f, 0f)), "before the trail, its first point");
            Assert.That(WormMath.TrailPoint(trail, 9f, out _), Is.EqualTo(new float2(1f, 2f)), "past it, its last");
        }

        [Test]
        public void Nearest_TheHolesRimOrTheBody_NotThePathTheBodyHasLeft()
        {
            using var trail = new NativeArray<WormTrail>(4, Allocator.Temp);
            var points = trail;
            points[0] = new WormTrail { Position = new float2(2f, 0f), Distance = 0f };
            points[1] = new WormTrail { Position = new float2(6f, 0f), Distance = 4f };
            points[2] = new WormTrail { Position = new float2(6f, 4f), Distance = 8f };
            points[3] = new WormTrail { Position = new float2(6f, 8f), Distance = 12f };

            Assert.That(WormMath.Nearest(new float2(-5f, 0f), float2.zero, 2f, trail, -1f), Is.EqualTo(3f).Within(1e-5f), "the hole's rim is nearest");
            Assert.That(WormMath.Nearest(new float2(6f, 9f), float2.zero, 2f, trail, -1f), Is.EqualTo(1f).Within(1e-5f), "the head is nearest");
            Assert.That(WormMath.Nearest(new float2(6f, -1f), float2.zero, 2f, trail, -1f), Is.EqualTo(1f).Within(1e-5f), "the whole trail is body");
            Assert.That(WormMath.Nearest(new float2(6f, -1f), float2.zero, 0.5f, trail, 8f), Is.EqualTo(5f).Within(1e-5f), "the body starts 8 along: the corner it has left doesn't count");
            Assert.That(WormMath.Nearest(new float2(1f, 0f), float2.zero, 2f, trail, -1f), Is.EqualTo(0f), "inside the hole");
        }

        [Test]
        public void LinkScale_NoneInTheHole_FullAtTheRim()
        {
            var end = WormMath.SpiralEnd(Turns);

            Assert.That(WormMath.LinkScale(-1f, Turns, 0.5f), Is.EqualTo(0f));
            Assert.That(WormMath.LinkScale(0f, Turns, 0.5f), Is.EqualTo(0f));
            Assert.That(WormMath.LinkScale(end * 0.5f, Turns, 0.5f), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(WormMath.LinkScale(end, Turns, 0.5f), Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void OpenStrength_EasesFromFlatToTheDepth_NeverJumping()
        {
            const float Step = 1f / 60f;
            Assert.That(WormMath.OpenStrength(0f, 1.5f, -0.99f), Is.EqualTo(0f));
            Assert.That(WormMath.OpenStrength(1.5f, 1.5f, -0.99f), Is.EqualTo(-0.99f).Within(1e-5f));

            var previous = 0f;
            for (var age = Step; age <= 1.5f; age += Step)
            {
                var strength = WormMath.OpenStrength(age, 1.5f, -0.99f);
                Assert.That(strength, Is.LessThanOrEqualTo(previous));
                Assert.That(previous - strength, Is.LessThan(0.02f), $"a jump at {age}");
                previous = strength;
            }
        }

        [Test]
        public void ReleaseStep_SpringsUpIntoABulge_UnderTheCrossLimit_ThenSettlesFlat()
        {
            var strength = -0.99f;
            var velocity = 0f;
            var highest = strength;
            var seconds = 0f;
            while (!WormMath.Settled(strength, velocity) && seconds < 10f)
            {
                WormMath.ReleaseStep(ref strength, ref velocity, 1f / 60f, 40f, 0.3f);
                highest = math.max(highest, strength);
                seconds += 1f / 60f;
            }

            Assert.That(highest, Is.GreaterThan(0.2f), "overshoots into a bulge");
            Assert.That(highest, Is.LessThan(GridSystem.MaxHoldStrength), "lines never cross");
            Assert.That(seconds, Is.LessThan(5f), "settles");
        }

        [Test]
        public void Twist_FollowsTheDepth_AndUnwindsInTheBulge()
        {
            Assert.That(WormMath.Twist(-0.99f, -0.99f, 1.5f), Is.EqualTo(-1.5f).Within(1e-5f));
            Assert.That(WormMath.Twist(0f, -0.99f, 1.5f), Is.EqualTo(0f));
            Assert.That(WormMath.Twist(0.3f, -0.99f, 1.5f), Is.GreaterThan(0f));
        }

        [Test]
        public void TryPlace_KeepsTheSeparationAndTheClearance()
        {
            // Room is tight here, so some tries find none (that hole just waits for the next interval).
            var random = Random.CreateFromIndex(1);
            var player = new float2(0f, -4f);
            using var holes = new NativeArray<float2>(new[] { new float2(0f, 4f) }, Allocator.Temp);
            var placed = 0;
            for (var i = 0; i < 50; i++)
            {
                if (!WormMath.TryPlace(ref random, new float2(-2.5f, -6f), new float2(2.5f, 6f), holes, 5f, player, 3f, out var position))
                {
                    continue;
                }

                placed++;
                Assert.That(math.distance(position, holes[0]), Is.GreaterThanOrEqualTo(5f));
                Assert.That(math.distance(position, player), Is.GreaterThanOrEqualTo(3f));
                Assert.That(math.all(math.abs(position) <= new float2(2.5f, 6f)), Is.True);
            }

            Assert.That(placed, Is.GreaterThan(25));
        }

        [Test]
        public void AWave_KeepsMoreWormsAndMakesThemUpSooner_AsItGoesOn()
        {
            Assert.That(WormMath.WaveWorms(0f, 3, 5), Is.EqualTo(3));
            Assert.That(WormMath.WaveWorms(0.5f, 3, 5), Is.EqualTo(4));
            Assert.That(WormMath.WaveWorms(0.9f, 3, 5), Is.EqualTo(5));
            Assert.That(WormMath.WaveInterval(0f, 3f, 1f), Is.EqualTo(3f));
            Assert.That(WormMath.WaveInterval(1f, 3f, 1f), Is.EqualTo(1f));
            Assert.That(WormMath.WaveInterval(2f, 3f, 1f), Is.EqualTo(1f));
        }

        [Test]
        public void Grows_WhenItsLastLinkHasComeOutOfTheCentre_UpToTheCeiling()
        {
            var step = math.radians(12f);
            Assert.That(WormMath.Grows(0f, 0, step, 10), Is.True, "the head first");
            Assert.That(WormMath.Grows(0f, 1, step, 10), Is.False, "still waiting in the centre");
            Assert.That(WormMath.Grows(0.01f, 1, step, 10), Is.True);
            Assert.That(WormMath.Grows(step * 3f + 0.01f, 4, step, 10), Is.True);
            Assert.That(WormMath.Grows(step * 3f - 0.01f, 4, step, 10), Is.False);
            Assert.That(WormMath.Grows(100f, 10, step, 10), Is.False, "the ceiling");
        }

        [Test]
        public void BurstInterval_ALongWormBurstsWithinTheLongest()
        {
            Assert.That(WormMath.BurstInterval(20, 0.05f), Is.EqualTo(0.05f));
            Assert.That(WormMath.BurstInterval(400, 0.05f) * 400, Is.EqualTo(WormMath.LongestBurst).Within(1e-4f));
        }

        [Test]
        public void TryPlace_TheFirstHole_KeepsOutOfTheMiddle()
        {
            var random = Random.CreateFromIndex(5);
            using var none = new NativeArray<float2>(0, Allocator.Temp);
            for (var i = 0; i < 20; i++)
            {
                Assert.That(WormMath.TryPlace(ref random, new float2(-2.5f, -6f), new float2(2.5f, 6f), none, 5f, new float2(100f), 3f, out var position), Is.True);
                Assert.That(math.length(position), Is.GreaterThan(3f), "room left for the others");
            }
        }

        [Test]
        public void TryPlace_KeepsInsideItsBounds_WhereTheyAreNotEven()
        {
            var random = Random.CreateFromIndex(3);
            using var none = new NativeArray<float2>(0, Allocator.Temp);
            for (var i = 0; i < 50; i++)
            {
                Assert.That(WormMath.TryPlace(ref random, new float2(-2.5f, -1.5f), new float2(2.5f, 6f), none, 5f, new float2(100f), 3f, out var position), Is.True);
                Assert.That(position.y, Is.GreaterThanOrEqualTo(-1.5f), "clear of the bottom");
                Assert.That(position.y, Is.LessThanOrEqualTo(6f));
            }
        }

        [Test]
        public void TryPlace_AWavesFive_FitInTheGamesField()
        {
            // The game's field less a hole's radius, and its margin at the bottom; the ship below.
            var random = Random.CreateFromIndex(9);
            using var holes = new NativeList<float2>(Allocator.Temp);
            for (var i = 0; i < 5; i++)
            {
                Assert.That(WormMath.TryPlace(ref random, new float2(-2.5f, -3.5f), new float2(2.5f, 6f), holes.AsArray(), 4.5f, new float2(0f, -6f), 3f, out var position), Is.True, $"hole {i + 1}");
                holes.Add(position);
            }
        }

        [Test]
        public void TryPlace_NoRoom_OpensNothing()
        {
            var random = Random.CreateFromIndex(1);
            using var holes = new NativeArray<float2>(new[] { float2.zero }, Allocator.Temp);

            Assert.That(WormMath.TryPlace(ref random, new float2(-1f, -1f), new float2(1f, 1f), holes, 5f, new float2(100f), 3f, out _), Is.False);
        }

        [Test]
        public void Avoid_NearAnEdge_TurnsInward_AndAwayFromAnotherHead()
        {
            using var none = new NativeArray<float2>(0, Allocator.Temp);
            Assert.That(WormMath.Avoid(new float2(2.4f, 0f), new float2(2.5f, 6f), 2f, none, -1, 5f).x, Is.LessThan(0f));
            Assert.That(WormMath.Avoid(float2.zero, new float2(2.5f, 6f), 2f, none, -1, 5f), Is.EqualTo(float2.zero));

            using var other = new NativeArray<float2>(new[] { float2.zero, new float2(0f, 4f) }, Allocator.Temp);
            Assert.That(WormMath.Avoid(float2.zero, new float2(2.5f, 6f), 2f, other, 0, 5f).y, Is.LessThan(0f));
        }
    }
}
