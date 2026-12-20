using BachAta.Presentation.Hud;
using NUnit.Framework;

namespace BachAta.Tests.Presentation
{
    internal class ScorePopupsTests
    {
        // The pop-in must start invisible, overshoot, and land exactly at full size.
        [Test]
        public void EaseOutBack_StartsAtZeroOvershootsAndLandsOnOne()
        {
            Assert.That(ScorePopups.EaseOutBack(0f), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(ScorePopups.EaseOutBack(0.6f), Is.GreaterThan(1f));
            Assert.That(ScorePopups.EaseOutBack(1f), Is.EqualTo(1f).Within(1e-5f));
        }
    }
}
