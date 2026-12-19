using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LunarDeploy.Tests.Effects
{
    /// <summary>
    /// A spark is drawn additively at its colour times its alpha, every visible pixel at full strength. In the
    /// HDR buffer a channel past 1 clips, so a spark whose weakest channel reaches 1 shows white, whatever its hue.
    /// </summary>
    internal class SparkColourTests
    {
        private const string Materials = "Assets/Art/Materials";

        [Test]
        public void EverySpark_KeepsItsHue_WhereItClips()
        {
            var guids = AssetDatabase.FindAssets("Spark t:Material", new[] { Materials });
            Assert.That(guids, Is.Not.Empty);
            foreach (var guid in guids)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                var shown = Clipped(material);
                Assert.That(Mathf.Min(shown.r, Mathf.Min(shown.g, shown.b)), Is.LessThan(0.8f), material.name + " clips to white");
            }
        }

        [Test]
        public void AWormsSparks_AreItsMagenta()
        {
            var worm = Clipped(Load("WormBar"));
            var spark = Clipped(Load("SparkWorm"));

            // The worm's glow clips to red and blue at full with little green: its sparks are the same.
            Assert.That(spark.r, Is.EqualTo(1f));
            Assert.That(spark.b, Is.EqualTo(1f));
            Assert.That(spark.g, Is.LessThan(0.5f));
            Assert.That(worm.r, Is.EqualTo(1f));
            Assert.That(worm.b, Is.EqualTo(1f));
        }

        private static Material Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>(Materials + "/" + name + ".mat");
        }

        private static Color Clipped(Material material)
        {
            var colour = material.GetColor("_BaseColor");
            return new Color(Mathf.Min(1f, colour.r * colour.a), Mathf.Min(1f, colour.g * colour.a), Mathf.Min(1f, colour.b * colour.a));
        }
    }
}
