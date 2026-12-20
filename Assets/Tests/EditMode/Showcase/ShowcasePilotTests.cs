using BachAta.Showcase;
using NUnit.Framework;
using Unity.Mathematics;

namespace BachAta.Tests.Showcase
{
    internal class ShowcasePilotTests
    {
        [Test]
        public void Avoid_ABulletHeadingForTheShip_PushesOffItsPath()
        {
            // Falling straight down, passing 0.3 to the ship's left: push right.
            var push = ShowcasePilot.Avoid(float2.zero, new float2(-0.3f, 2f), new float2(0f, -5f), 1f, 0.5f);

            Assert.That(push.x, Is.GreaterThan(0f));
            Assert.That(push.y, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void Avoid_OutOfReachOrPastItsHorizon_NoPush()
        {
            Assert.That(ShowcasePilot.Avoid(float2.zero, new float2(3f, 0f), float2.zero, 1f, 0.5f), Is.EqualTo(float2.zero));
            Assert.That(ShowcasePilot.Avoid(float2.zero, new float2(0f, 8f), new float2(0f, -5f), 1f, 0.5f), Is.EqualTo(float2.zero), "arrives after the horizon");
        }

        [Test]
        public void Seek_EasesOffNearTheGoal()
        {
            Assert.That(math.length(ShowcasePilot.Seek(float2.zero, new float2(4f, 0f))), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(math.length(ShowcasePilot.Seek(float2.zero, new float2(0.25f, 0f))), Is.EqualTo(0.25f).Within(1e-5f));
        }
    }
}
