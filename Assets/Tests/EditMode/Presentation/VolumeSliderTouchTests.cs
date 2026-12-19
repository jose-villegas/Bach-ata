using LunarDeploy.Editor.Setup;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// The volume sliders take a finger anywhere on their row, as tall as the card's buttons, not only on the thin
    /// bar: a clear graphic on the slider spans it. A copy of the shipped card is laid out to measure them.
    /// </summary>
    internal class VolumeSliderTouchTests
    {
        private const float ButtonHeight = 52f;

        private GameObject card;

        [SetUp]
        public void SetUp()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
            card = Object.Instantiate(root.transform.Find("SafeArea/OptionsPopup/OptionsCard").gameObject);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)card.transform);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(card);
        }

        [TestCase("MUSICRow")]
        [TestCase("SFXRow")]
        public void TheSlider_TakesAPressOnItsWholeRow_AsTallAsTheButtons(string row)
        {
            var slider = card.transform.Find("Volume/" + row).GetComponentInChildren<Slider>(true);
            var rect = ((RectTransform)slider.transform).rect;
            Assert.That(rect.height, Is.GreaterThanOrEqualTo(ButtonHeight), "the slider's height is its touch area");

            Assert.That(slider.TryGetComponent<Image>(out var hit), Is.True, "no graphic on the slider: only the bar takes a press");
            Assert.That(hit.raycastTarget, Is.True);
            Assert.That(hit.color.a, Is.Zero, "the hit area is clear; the bar is the slider's look");

            var bar = ((RectTransform)slider.transform.Find("Background")).rect;
            Assert.That(bar.height, Is.LessThan(rect.height / 2f), "the bar stays thin across the row's middle");
            var knob = slider.handleRect.rect;
            Assert.That(knob.width, Is.GreaterThanOrEqualTo(24f));
            Assert.That(knob.height, Is.GreaterThanOrEqualTo(36f));
        }
    }
}
