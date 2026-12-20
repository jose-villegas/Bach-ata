using BachAta.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace BachAta.Tests.Presentation
{
    internal class GlowCaptureTests
    {
        // The grid shader maps world to capture UV with this rect; a wrong rect misplaces every glow.
        [Test]
        public void WorldRect_PortraitCamera_CoversItsView()
        {
            var rect = GlowCapture.WorldRect(new Vector3(1f, 2f, -10f), orthographicSize: 8f, aspect: 9f / 16f);

            Assert.That(rect.x, Is.EqualTo(1f - 4.5f).Within(1e-5f));
            Assert.That(rect.y, Is.EqualTo(2f - 8f).Within(1e-5f));
            Assert.That(rect.z, Is.EqualTo(9f).Within(1e-5f));
            Assert.That(rect.w, Is.EqualTo(16f).Within(1e-5f));
        }
    }
}
