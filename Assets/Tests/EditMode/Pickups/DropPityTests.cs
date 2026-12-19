using LunarDeploy.Pickups;
using LunarDeploy.Rules;
using LunarDeploy.Simulation;
using NUnit.Framework;
using Unity.Mathematics;

namespace LunarDeploy.Tests.Pickups
{
    internal class DropPityTests
    {
        [TestCase(3, 3, 3, 3, 0f)]
        [TestCase(0, 3, 1, 3, 1f)]
        [TestCase(1, 3, 1, 3, 8f / 9f)]
        [TestCase(3, 3, 2, 3, 1f / 3f)]
        public void HealthNeed_IsTheHealthMissingAcrossEveryLife(int health, int max, int lives, int maxLives, float expected)
        {
            Assert.That(DropPity.HealthNeed(health, max, lives, maxLives), Is.EqualTo(expected).Within(1e-5f));
        }

        [TestCase(0, 0, 0f)]
        [TestCase(10, 0, 1f)]
        [TestCase(5, 0, 0.5f)]
        [TestCase(5, 2, 0f)]
        [TestCase(20, 2, 0.5f)]
        public void PowerDeficit_TrailsThePaceOnly(int rounds, int level, float expected)
        {
            Assert.That(DropPity.PowerDeficit(rounds, paceRounds: 10, level, topLevel: 4), Is.EqualTo(expected).Within(1e-5f));
        }

        [TestCase(0f, 0f)]
        [TestCase(30f, 0.25f)]
        [TestCase(60f, 0.5f)]
        [TestCase(600f, 0.5f)]
        public void FullShare_RisesEvenlyToItsCap(float seconds, float expected)
        {
            Assert.That(DropPity.FullShare(seconds, 0.5f, 60f), Is.EqualTo(expected).Within(1e-6f));
        }

        [Test]
        public void Lean_MovesEachShareToTheOther_AndBothAtOnceCancel()
        {
            AssertNear(DropPity.Lean(0.1f, 0.1f, 0.5f, 0f), new float2(0.15f, 0.05f));
            AssertNear(DropPity.Lean(0.1f, 0.1f, 0f, 0.5f), new float2(0.05f, 0.15f));
            AssertNear(DropPity.Lean(0.1f, 0.1f, 0.5f, 0.5f), new float2(0.1f, 0.1f));
        }

        [Test]
        public void Chances_HeldFullLong_LeanAtMostTheCap_NeverAllTheWay()
        {
            var rules = new WinRules { FullPity = 0.9f, FullPitySeconds = 60f };
            var maxPower = DropPity.Chances(0.1f, 0.1f, 0f, 0f, new GameState { FullPowerSeconds = 1000f }, rules);
            AssertNear(maxPower, new float2(0.19f, 0.01f));
            var fullHealth = DropPity.Chances(0.1f, 0.1f, 0f, 0f, new GameState { FullHealthSeconds = 30f }, rules);
            AssertNear(fullHealth, new float2(0.055f, 0.145f), "halfway up the ramp");
        }

        [Test]
        public void Boost_ScalesUpToTheCap_AndNeverPastCertainty()
        {
            Assert.That(DropPity.Boost(0.2f, 0f, 0.3f), Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(DropPity.Boost(0.2f, 1f, 0.3f), Is.EqualTo(0.26f).Within(1e-6f));
            Assert.That(DropPity.Boost(0.2f, 0.5f, 0.15f), Is.EqualTo(0.215f).Within(1e-6f));
            Assert.That(DropPity.Boost(0.9f, 1f, 0.3f), Is.EqualTo(1f));
        }

        private static void AssertNear(float2 actual, float2 expected, string message = "")
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-5f), message);
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-5f), message);
        }
    }
}
