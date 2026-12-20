using BachAta.Presentation;
using NUnit.Framework;

namespace BachAta.Tests.Presentation
{
    internal class PortraitViewportTests
    {
        private const float Portrait = 9f / 16f;

        [Test]
        public void ViewportFor_WideScreen_PillarboxesCentred()
        {
            var rect = PortraitViewport.ViewportFor(16f / 9f, Portrait);

            Assert.That(rect.height, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(rect.width * (16f / 9f), Is.EqualTo(Portrait).Within(1e-5f));
            Assert.That(rect.x + rect.width * 0.5f, Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void ViewportFor_TallerThanTarget_LetterboxesCentred()
        {
            var rect = PortraitViewport.ViewportFor(9f / 20f, Portrait);

            Assert.That(rect.width, Is.EqualTo(1f).Within(1e-5f));
            Assert.That((9f / 20f) / rect.height, Is.EqualTo(Portrait).Within(1e-5f));
            Assert.That(rect.y + rect.height * 0.5f, Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void ViewportFor_ExactAspect_FillsScreen()
        {
            var rect = PortraitViewport.ViewportFor(Portrait, Portrait);

            Assert.That(rect.width, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(rect.height, Is.EqualTo(1f).Within(1e-5f));
        }
    }
}
