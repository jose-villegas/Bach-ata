using LunarDeploy.Player;
using NUnit.Framework;

namespace LunarDeploy.Tests.Player
{
    internal class ShieldMathTests
    {
        [Test]
        public void Gain_AddsToThePool_AndALevel_TheLevelSettingTheMost()
        {
            var shield = new Shield { Points = 33, Level = 1, PerLevel = 50, Levels = 4 };

            ShieldMath.Gain(ref shield);

            Assert.That(shield.Level, Is.EqualTo(2));
            Assert.That(shield.Points, Is.EqualTo(83), "50 more on what was left, not a full level");
            Assert.That(ShieldMath.Cap(shield), Is.EqualTo(100), "level 2 holds 100 at most");
            Assert.That(ShieldMath.Left(shield), Is.EqualTo(0.83f).Within(1e-5f));
        }

        [Test]
        public void Gain_AtTheTopLevel_RefillsUpToItsMost()
        {
            var shield = new Shield { Points = 170, Level = 4, PerLevel = 50, Levels = 4 };

            ShieldMath.Gain(ref shield);

            Assert.That(shield.Level, Is.EqualTo(4));
            Assert.That(shield.Points, Is.EqualTo(200));
            Assert.That(ShieldMath.AtTop(shield), Is.True);
        }

        [Test]
        public void Spend_TakesFromThePool_AndRunDryTheLevelGoesWithIt()
        {
            var shield = new Shield { Points = 83, Level = 2, PerLevel = 50, Levels = 4 };

            Assert.That(ShieldMath.Spend(ref shield, 40), Is.EqualTo(40));
            Assert.That(shield.Points, Is.EqualTo(43));
            Assert.That(shield.Level, Is.EqualTo(2), "a level is not lost with 50 points: only with the last");

            Assert.That(ShieldMath.Spend(ref shield, 60), Is.EqualTo(43), "no more than it holds");
            Assert.That(shield.Points, Is.Zero);
            Assert.That(shield.Level, Is.Zero);
            Assert.That(ShieldMath.Left(shield), Is.Zero);
        }

        [Test]
        public void BreakScale_EachOutlineBiggerThanTheLast_TheFirstBiggerThanTheShield()
        {
            var shield = new Shield { Size = 2f, BreakGrowth = 1.5f };

            Assert.That(ShieldMath.BreakScale(shield, 0), Is.EqualTo(3f).Within(1e-5f));
            Assert.That(ShieldMath.BreakScale(shield, 1), Is.EqualTo(4.5f).Within(1e-5f));
        }

        [TestCase(50, 3, 3)]
        [TestCase(50, 80, 50)]
        [TestCase(0, 3, 0)]
        [TestCase(50, -2, 0)]
        public void Exchange_EachSideLosesWhatTheyHoldInCommon(int shield, int other, int expected)
        {
            Assert.That(ShieldMath.Exchange(shield, other), Is.EqualTo(expected));
        }
    }
}
