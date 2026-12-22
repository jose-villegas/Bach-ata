using BachAta.Effects;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Grid = BachAta.Effects.Grid;

namespace BachAta.Tests.Effects
{
    internal class GridRenderTests
    {
        [Test]
        public void OnlyTheGridUsesDottedShading()
        {
            var grid = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Grid.mat");
            var wave = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/ShockwaveRing.mat");
            Assert.That(wave.shader, Is.EqualTo(grid.shader));
            Assert.That(wave.IsKeywordEnabled("_DOTTED_GRID"), Is.False);
            Assert.That(grid.IsKeywordEnabled("_DOTTED_GRID"), Is.True);
            var steps = grid.GetFloat("_Divisions");
            Assert.That(steps, Is.GreaterThanOrEqualTo(2f));
            Assert.That(steps, Is.EqualTo(Mathf.Round(steps)));
            Assert.That(grid.GetFloat("_FillLight"), Is.InRange(0.01f, 0.99f));
            Assert.That(grid.GetFloat("_JointLight"), Is.GreaterThan(1f));
            Assert.That(grid.GetFloat("_GlowStrength"), Is.Positive);
            Assert.That(grid.GetFloat("_Spread"), Is.Positive);
            Assert.That(wave.GetFloat("_GlowStrength"), Is.Zero);
        }

        [Test]
        public void EveryCellUsesTheSameDiagonalAsScarMapping()
        {
            var grid = new Grid { Columns = 2, Rows = 2 };
            var size = GridRenderSystem.SurfaceSize(grid);
            Assert.That(size, Is.EqualTo(new int2(3, 3)));
            var indices = GridRenderSystem.Triangles(size);
            Assert.That(indices, Is.EqualTo(new[]
            {
                0, 3, 1, 1, 3, 4,  1, 4, 2, 2, 4, 5,
                3, 6, 4, 4, 6, 7,  4, 7, 5, 5, 7, 8,
            }));
        }

        [Test]
        public void ExtraVerticesFollowTheWarpWithoutChangingTheSprings()
        {
            var grid = new Grid { Columns = 3, Rows = 2 };
            var size = GridRenderSystem.SurfaceSize(grid);
            Assert.That(size, Is.EqualTo(new int2(5, 3)));
            var samples = new float2[grid.Count];
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = new float2(i, i * i);
            }

            using var points = new NativeArray<float2>(samples, Allocator.Temp);
            for (var i = 0; i < points.Length; i++)
            {
                var vertex = new int2(i % grid.Columns, i / grid.Columns) * 2;
                Assert.That(GridRenderSystem.SurfaceOffset(vertex, grid.Columns, points), Is.EqualTo(samples[i]));
            }

            Assert.That(GridRenderSystem.SurfaceOffset(new int2(3, 1), grid.Columns, points), Is.EqualTo(new float2(3, 10)));
            Assert.That(GridRenderSystem.SurfaceOffset(new int2(4, 1), grid.Columns, points), Is.EqualTo(new float2(3.5f, 14.5f)));
            Assert.That(GridRenderSystem.SurfaceOffset(new int2(3, 2), grid.Columns, points), Is.EqualTo(new float2(4.5f, 20.5f)));
        }

        [TestCase(23, 38)]
        [TestCase(111, 182)]
        public void RenderingTheSubdividedMeshKeepsOneWarpTexelPerSpring(int columns, int rows)
        {
            var texture = Shader.GetGlobalTexture("_GridWarpTex");
            var size = Shader.GetGlobalVector("_GridWarpSize");
            var parameters = Shader.GetGlobalVector("_GridWarpParams");
            try
            {
                using var world = new World("GridRenderTest");
                var render = world.CreateSystemManaged<GridRenderSystem>();
                var manager = world.EntityManager;
                var grid = new Grid { Columns = columns, Rows = rows, Spacing = 0.5f };
                var entity = manager.CreateEntity(typeof(Grid), typeof(GridMaterial));
                manager.SetComponentData(entity, grid);
                var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Grid.mat");
                manager.SetComponentData(entity, new GridMaterial { Value = material });
                var points = manager.AddBuffer<GridDisplacement>(entity);
                points.Resize(grid.Count, NativeArrayOptions.ClearMemory);
                var offset = new float2(-0.25f, 0.5f);
                points[grid.Count - 1] = new GridDisplacement { Value = offset };

                render.Update();

                var warp = (Texture2D)Shader.GetGlobalTexture("_GridWarpTex");
                Assert.That(warp.width, Is.EqualTo(columns));
                Assert.That(warp.height, Is.EqualTo(rows));
                Assert.That(warp.GetPixelData<half2>(0)[grid.Count - 1], Is.EqualTo(new half2(offset)));
            }
            finally
            {
                Shader.SetGlobalTexture("_GridWarpTex", texture);
                Shader.SetGlobalVector("_GridWarpSize", size);
                Shader.SetGlobalVector("_GridWarpParams", parameters);
            }
        }
    }
}
