using System.Linq;
using LunarDeploy.Editor.Setup;
using LunarDeploy.Presentation.Hud;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LunarDeploy.Tests.Presentation
{
    /// <summary>
    /// Every neon frame runs capsules of light round its line: the rim shader, fed by NeonRim through two extra
    /// uv channels. A frame left on the plain glow, or a canvas that drops a channel, shows a still frame or a
    /// capsule that doesn't follow the line.
    /// </summary>
    internal class NeonRimTests
    {
        private const string FramePath = "Assets/Art/UI/Frame.png";
        private const string RimPath = "Assets/Art/UI/UINeonRim.mat";

        private GameObject made;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(made);
        }

        [Test]
        public void EveryFrameInTheHud_RunsTheRim()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(MenuBuilder.HudPath);
            var frame = AssetDatabase.LoadAssetAtPath<Sprite>(FramePath);
            var rim = AssetDatabase.LoadAssetAtPath<Material>(RimPath);
            var frames = root.GetComponentsInChildren<Image>(true).Where(image => image.sprite == frame).ToList();

            Assert.That(frames, Is.Not.Empty);
            foreach (var image in frames)
            {
                Assert.That(image.material, Is.EqualTo(rim), image.name);
                Assert.That(image.GetComponent<NeonRim>(), Is.Not.Null, image.name);
            }

            var channels = root.GetComponent<Canvas>().additionalShaderChannels;
            Assert.That(channels & AdditionalCanvasShaderChannels.TexCoord1, Is.Not.Zero, "the frame's place");
            Assert.That(channels & AdditionalCanvasShaderChannels.TexCoord2, Is.Not.Zero, "the line's half size");
        }

        [Test]
        public void TheRimShader_Compiles()
        {
            var rim = AssetDatabase.LoadAssetAtPath<Material>(RimPath);

            Assert.That(rim.shader.name, Is.EqualTo("LunarDeploy/UINeonRim"));
            Assert.That(ShaderUtil.ShaderHasError(rim.shader), Is.False);
        }

        [Test]
        public void EachVertex_HasItsPlaceFromTheCentre_AndTheLinesHalfSize()
        {
            made = new GameObject("Frame", typeof(RectTransform));
            var rect = (RectTransform)made.transform;
            rect.sizeDelta = new Vector2(200f, 100f);
            rect.pivot = Vector2.zero;
            var image = made.AddComponent<Image>();
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(FramePath);
            image.type = Image.Type.Sliced;
            var rim = made.AddComponent<NeonRim>();
            var mesh = new VertexHelper();
            var corner = new Vector3(0f, 0f);
            var edge = new Vector3(200f, 30f);
            mesh.AddVert(corner, Color.white, Vector4.zero);
            mesh.AddVert(edge, Color.white, Vector4.zero);

            rim.ModifyMesh(mesh);

            var vertex = new UIVertex();
            mesh.PopulateUIVertex(ref vertex, 0);
            Assert.That((Vector2)vertex.uv1, Is.EqualTo(new Vector2(-100f, -50f)));
            Assert.That((Vector2)vertex.uv2, Is.EqualTo(new Vector2(91f, 41f)), "the rect inset to the sprite's line");
            mesh.PopulateUIVertex(ref vertex, 1);
            Assert.That((Vector2)vertex.uv1, Is.EqualTo(new Vector2(100f, -20f)));
            mesh.Dispose();
        }
    }
}
