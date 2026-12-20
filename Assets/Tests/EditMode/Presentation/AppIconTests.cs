using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace BachAta.Tests.Presentation
{
    internal class AppIconTests
    {
        [Test]
        public void Player_UsesTheStudioIdentityAndAppIcon()
        {
            Assert.That(PlayerSettings.companyName, Is.EqualTo("Baiyuandian"));
            Assert.That(PlayerSettings.productName, Is.EqualTo("Bach-ata"));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.baiyuandian.bachata"));

            var icon = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any).Single();
            Assert.That(AssetDatabase.GetAssetPath(icon), Is.EqualTo("Assets/Art/AppIcon/Bach-ata.png"));
            Assert.That(icon.width, Is.EqualTo(1024));
            Assert.That(icon.height, Is.EqualTo(icon.width));
        }

        [Test]
        public void Android_EveryAdaptiveSizeHasSkyBehindTheShip()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Assert.Ignore("Android Build Support is not installed.");
            }

            var target = NamedBuildTarget.Android;
            var slots = PlayerSettings.GetSupportedIconKinds(target)
                .SelectMany(kind => PlayerSettings.GetPlatformIcons(target, kind))
                .Where(slot => slot.maxLayerCount == 2).ToArray();

            Assert.That(slots, Is.Not.Empty);
            foreach (var slot in slots)
            {
                AssertLayer(slot.GetTexture(0), "Background", slot.width);
                AssertLayer(slot.GetTexture(1), "Foreground", slot.width);
            }
        }

        private static void AssertLayer(Texture2D layer, string name, int size)
        {
            Assert.That(AssetDatabase.GetAssetPath(layer), Is.EqualTo($"Assets/Art/AppIcon/{name}.png"));
            Assert.That(layer.width, Is.GreaterThanOrEqualTo(size));
            Assert.That(layer.height, Is.EqualTo(layer.width));
        }
    }
}
