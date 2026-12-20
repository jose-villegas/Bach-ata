using BachAta.Weapons;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Weapons
{
    internal class EmitterPatternsTests
    {
        private const float Tolerance = 1e-4f;

        [Test]
        public void Direction_RadialCount4_EvenlySpacedUnitVectors()
        {
            const int count = 4;
            var sum = float2.zero;

            for (var i = 0; i < count; i++)
            {
                var direction = EmitterPatterns.Direction(EmitterPattern.Radial, i, count, 0f, 0f, float2.zero);
                Assert.That(math.length(direction), Is.EqualTo(1f).Within(Tolerance));

                math.sincos(i * (2f * math.PI / count), out var expectedSin, out var expectedCos);
                Assert.That(direction.x, Is.EqualTo(expectedCos).Within(Tolerance));
                Assert.That(direction.y, Is.EqualTo(expectedSin).Within(Tolerance));

                sum += direction;
            }

            // Evenly spaced around a full ring: the vectors cancel out.
            Assert.That(math.length(sum), Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void Direction_Spiral_UsesVolleyAngleAsRingStart()
        {
            const float volleyAngle = math.PI / 3f;

            var direction = EmitterPatterns.Direction(EmitterPattern.Spiral, 0, 5, 0f, volleyAngle, float2.zero);

            math.sincos(volleyAngle, out var expectedSin, out var expectedCos);
            Assert.That(direction.x, Is.EqualTo(expectedCos).Within(Tolerance));
            Assert.That(direction.y, Is.EqualTo(expectedSin).Within(Tolerance));
        }

        [Test]
        public void Direction_Aimed_SingleShotEqualsAimVector()
        {
            var aim = math.normalize(new float2(1f, 1f));

            var direction = EmitterPatterns.Direction(EmitterPattern.Aimed, 0, 1, math.PI / 4f, 0f, aim);

            Assert.That(direction.x, Is.EqualTo(aim.x).Within(Tolerance));
            Assert.That(direction.y, Is.EqualTo(aim.y).Within(Tolerance));
        }

        [Test]
        public void Direction_Aimed_MiddleShotOfFanIsCentredOnAimVector()
        {
            var aim = math.normalize(new float2(0f, 1f));

            // Odd count: the middle index has a zero FanOffset, so it points exactly at aim.
            var direction = EmitterPatterns.Direction(EmitterPattern.Aimed, 1, 3, math.PI / 2f, 0f, aim);

            Assert.That(direction.x, Is.EqualTo(aim.x).Within(Tolerance));
            Assert.That(direction.y, Is.EqualTo(aim.y).Within(Tolerance));
        }

        [Test]
        public void Direction_Fan_SingleShotPointsStraightDown()
        {
            var direction = EmitterPatterns.Direction(EmitterPattern.Fan, 0, 1, math.PI / 2f, 0f, float2.zero);

            Assert.That(direction.x, Is.EqualTo(0f).Within(Tolerance));
            Assert.That(direction.y, Is.EqualTo(-1f).Within(Tolerance));
        }

        [Test]
        public void FanOffset_CountOne_ReturnsZero()
        {
            var offset = EmitterPatterns.FanOffset(0, 1, math.PI);

            Assert.That(offset, Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void FanOffset_CountGreaterThanOne_SymmetricAroundZero()
        {
            const int count = 3;
            const float spread = math.PI / 2f;

            var first = EmitterPatterns.FanOffset(0, count, spread);
            var middle = EmitterPatterns.FanOffset(1, count, spread);
            var last = EmitterPatterns.FanOffset(2, count, spread);

            Assert.That(first, Is.EqualTo(-last).Within(Tolerance));
            Assert.That(middle, Is.EqualTo(0f).Within(Tolerance));
        }
    }
}
