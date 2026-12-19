using LunarDeploy.Presentation.Audio;
using NUnit.Framework;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>The timing of the sounds a volume slider makes while it moves.</summary>
    internal class VolumePreviewTests
    {
        private static readonly VolumePreview.Tuning Tuning = VolumePreview.Tuning.Default;

        [Test]
        public void EffectsTick_TheFirstMoveTicks_TheNextOnlyAfterTheInterval()
        {
            var preview = new VolumePreview();
            Assert.That(preview.EffectsTick(10f, Tuning), Is.True, "the first move is heard at once");
            Assert.That(preview.EffectsTick(10f + Tuning.TickSeconds * 0.5f, Tuning), Is.False, "a drag is a patter, not a buzz");
            Assert.That(preview.EffectsTick(10f + Tuning.TickSeconds, Tuning), Is.True);
        }

        [Test]
        public void MusicFade_IsSilentUntilTheSliderMoves()
        {
            var preview = new VolumePreview();
            Assert.That(preview.MusicFade(5f, Tuning), Is.Zero);
        }

        [Test]
        public void MusicFade_HoldsWhileTheSliderMoves_ThenFadesOutAfterItRests()
        {
            var preview = new VolumePreview();
            preview.MusicMoved(1f);
            Assert.That(preview.MusicFade(1f + Tuning.HoldSeconds, Tuning), Is.EqualTo(1f), "held at full until the hold ends");

            preview.MusicMoved(2f);
            Assert.That(preview.MusicFade(2f + Tuning.HoldSeconds, Tuning), Is.EqualTo(1f), "each move holds it again");
            Assert.That(preview.MusicFade(2f + Tuning.HoldSeconds + Tuning.FadeSeconds * 0.5f, Tuning), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(preview.MusicFade(2f + Tuning.HoldSeconds + Tuning.FadeSeconds, Tuning), Is.Zero, "gone once the fade ends");
        }
    }
}
