using System.Linq;
using LunarDeploy.Editor.Setup;
using LunarDeploy.Presentation.Audio;
using LunarDeploy.Presentation.Hud;
using LunarDeploy.Presentation.Localization;
using LunarDeploy.Presentation.Vibration;
using NUnit.Framework;
using Shared.Localization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// The haptics follow the sound cues, a player feeling the hits and the kills but not every shot, at the intensity
    /// the options' VIBRATION slider sets and saves.
    /// </summary>
    internal class HapticCuesTests
    {
        private const string IntensityKey = "HapticIntensity";

        private GameObject made;
        private bool hadIntensity;
        private float savedIntensity;

        [SetUp]
        public void SetUp()
        {
            hadIntensity = PlayerPrefs.HasKey(IntensityKey);
            savedIntensity = PlayerPrefs.GetFloat(IntensityKey);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(made);
            if (hadIntensity)
            {
                PlayerPrefs.SetFloat(IntensityKey, savedIntensity);
            }
            else
            {
                PlayerPrefs.DeleteKey(IntensityKey);
            }
        }

        [Test]
        public void TheHud_HasAVibrationRowUnderTheEffects_WiredToTheView()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
            var volume = root.transform.Find("SafeArea/OptionsPopup/OptionsCard/Volume");
            var rows = volume.Cast<Transform>().Select(row => row.name).ToArray();
            var row = volume.Find("VIBRATIONRow");
            var view = new SerializedObject(root.GetComponent<HudView>());

            Assert.That(root.GetComponent<HapticCues>(), Is.Not.Null);
            Assert.That(rows, Is.EqualTo(new[] { "MUSICRow", "SFXRow", "VIBRATIONRow", "LanguageRow" }));
            Assert.That(view.FindProperty("vibrationSlider").objectReferenceValue, Is.EqualTo(row.GetComponentInChildren<Slider>(true)));
            Assert.That(row.Find("Label").GetComponent<LocalizedText>().Key, Is.EqualTo(LocalizationKeys.Options.Vibration));
            Assert.That(row.GetComponentInChildren<Slider>(true).onValueChanged.GetPersistentEventCount(), Is.Zero);
        }

        [Test]
        public void ShotsAndBulletsOnEnemies_PlayNoPulse_AndALostLifeOutweighsAKill()
        {
            var haptics = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath).GetComponent<HapticCues>();

            Assert.That(haptics.PulseFor(SoundCue.Shot).Strength, Is.Zero);
            Assert.That(haptics.PulseFor(SoundCue.EnemyHit).Strength, Is.Zero);
            Assert.That(haptics.PulseFor(SoundCue.LifeLost).Strength, Is.GreaterThan(haptics.PulseFor(SoundCue.Kill).Strength));
            Assert.That(haptics.PulseFor(SoundCue.LifeLost).Milliseconds, Is.GreaterThan(0));
        }

        [Test]
        public void TheIntensity_IsSaved_AndReadByTheNextHaptics()
        {
            made = new GameObject("Haptics", typeof(HapticCues));
            made.GetComponent<HapticCues>().Intensity = 0.3f;

            var next = new GameObject("Next", typeof(HapticCues));
            try
            {
                Assert.That(PlayerPrefs.GetFloat(IntensityKey), Is.EqualTo(0.3f));
                Assert.That(next.GetComponent<HapticCues>().Intensity, Is.EqualTo(0.3f));
            }
            finally
            {
                Object.DestroyImmediate(next);
            }
        }
    }
}
