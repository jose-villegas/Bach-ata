using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BachAta.Tests.Effects
{
    internal class NeonBodyTests
    {
        [TestCase("Player", 32, 32)]
        [TestCase("Scout", 32, 32)]
        [TestCase("Turret", 32, 32)]
        [TestCase("Gunship", 40, 39)]
        [TestCase("Loom", 32, 32)]
        [TestCase("WormLoop", 32, 32)]
        [TestCase("HealthPickup", 32, 32)]
        [TestCase("PowerPickup", 31, 21)]
        [TestCase("ShieldPickup", 32, 32)]
        [TestCase("WormBar", 32, 16)]
        public void SolidStrokesLeaveTheGridVisibleInGapsAndShotsOnTop(string name, int x, int y)
        {
            var body = MaterialFor(name);
            Assert.That(body.enableInstancing, Is.True);
            Assert.That(body.GetColor("_BaseColor").a, Is.EqualTo(1f));
            Assert.That(body.shader.name, Is.EqualTo("BachAta/NeonOutline"));
            Assert.That(body.shader.isSupported, Is.True);
            var strength = body.GetFloat("_Strength");
            Assert.That(body.renderQueue, Is.GreaterThan(MaterialFor("Grid").renderQueue));
            foreach (var shot in new[] { "PlayerBullet", "ScoutBullet", "TurretBullet", "GunshipBullet" })
            {
                Assert.That(body.renderQueue, Is.LessThan(MaterialFor(shot).renderQueue), shot);
            }

            // Read the source image so the player textures can stay GPU-only.
            var image = new Texture2D(2, 2);
            try
            {
                Assert.That(image.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(body.mainTexture))), Is.True);
                Assert.That(image.GetPixel(x, y).a * strength, Is.LessThan(0.5f));
                Assert.That(image.GetPixel(0, 0).a, Is.Zero);
                var solid = 0;
                foreach (var pixel in image.GetPixels32())
                {
                    if (pixel.a * strength >= 255f)
                    {
                        solid++;
                    }
                }

                Assert.That(solid, Is.GreaterThan(image.width * image.height / 24));
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        private static Material MaterialFor(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Materials/{name}.mat");
        }
    }
}
