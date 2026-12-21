using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Effects
{
    /// <summary>
    /// Draws the <see cref="Shockwave"/> as a neon ring: a thin band whose edge is the wave front
    /// (what it reaches explodes), fading as it grows. One mesh of a fixed number of segments,
    /// rewritten only while a wave runs; one draw call with the grid's additive line shader.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ShockwaveRenderSystem : SystemBase
    {
        private const int Segments = 128;

        // In front of the grid (z = 5), behind the sprites (near z = 0).
        private const float Depth = 4f;

        private Mesh mesh;
        private NativeArray<Vertex> vertices;

        protected override void OnCreate()
        {
            RequireForUpdate<Shockwave>();
            RequireForUpdate<ShockwaveSettings>();
        }

        protected override void OnDestroy()
        {
            if (vertices.IsCreated)
            {
                vertices.Dispose();
            }

            if (mesh == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(mesh);
            }
            else
            {
                Object.DestroyImmediate(mesh);
            }
        }

        protected override void OnUpdate()
        {
            var wave = SystemAPI.GetSingleton<Shockwave>();
            var settings = SystemAPI.GetSingleton<ShockwaveSettings>();
            if (!wave.Active || !settings.RingMaterial.IsValid())
            {
                return;
            }

            if (mesh == null)
            {
                Build();
            }

            // Bright as it leaves the ship, gone by the edge of the board.
            var fade = 1f - math.saturate(wave.Radius / settings.MaxRadius);
            Fill(wave, settings.RingThickness, fade);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers);
            Graphics.RenderMesh(new RenderParams(settings.RingMaterial.Value) { shadowCastingMode = ShadowCastingMode.Off }, mesh, 0, Matrix4x4.identity);
        }

        // The band's outer edge is the wave front; it thickens inward.
        private void Fill(in Shockwave wave, float thickness, float fade)
        {
            var inner = math.max(0f, wave.Radius - thickness);
            // GridLines uses alpha for the material tint and RGB for the web's extra colour.
            var color = new float4(0f, 0f, 0f, fade);
            for (var i = 0; i <= Segments; i++)
            {
                math.sincos(2f * math.PI * i / Segments, out var sin, out var cos);
                var direction = new float2(cos, sin);
                vertices[i * 2] = new Vertex { Position = new float3(wave.Origin + direction * wave.Radius, Depth), Color = color };
                vertices[i * 2 + 1] = new Vertex { Position = new float3(wave.Origin + direction * inner, Depth), Color = color };
            }
        }

        private void Build()
        {
            var count = (Segments + 1) * 2;
            vertices = new NativeArray<Vertex>(count, Allocator.Persistent);
            mesh = new Mesh { name = "ShockwaveRing", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4));

            var indices = new int[Segments * 6];
            for (var i = 0; i < Segments; i++)
            {
                var outer = i * 2;
                indices[i * 6] = outer;
                indices[i * 6 + 1] = outer + 1;
                indices[i * 6 + 2] = outer + 2;
                indices[i * 6 + 3] = outer + 2;
                indices[i * 6 + 4] = outer + 1;
                indices[i * 6 + 5] = outer + 3;
            }

            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public float3 Position;
            public float4 Color;
        }
    }
}
