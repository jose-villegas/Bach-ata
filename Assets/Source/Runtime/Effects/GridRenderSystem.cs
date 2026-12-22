using System.Runtime.InteropServices;
using BachAta.Bosses;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Effects
{
    /// <summary>
    /// Subdivides the spring mesh for finer lighting and dots. Scars use the same surface.
    /// Sparks sample the original spring displacements in <c>_GridWarpTex</c>.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class GridRenderSystem : SystemBase
    {
        /// <summary>The grid's own render layer, so the glow capture can skip it (no feedback).</summary>
        public const int Layer = 27;

        // Behind every sprite (they sit near z = 0; the camera looks down +z).
        private const float Depth = 5f;
        private const int Subdivision = 2;

        private static readonly int WarpTextureId = Shader.PropertyToID("_GridWarpTex");
        private static readonly int WarpParamsId = Shader.PropertyToID("_GridWarpParams");
        private static readonly int WarpSizeId = Shader.PropertyToID("_GridWarpSize");

        private Mesh mesh;
        private NativeArray<Vertex> vertices;
        private Texture2D warp;

        protected override void OnCreate()
        {
            RequireForUpdate<Grid>();
            RequireForUpdate<GridMaterial>();
        }

        protected override void OnDestroy()
        {
            if (vertices.IsCreated)
            {
                vertices.Dispose();
            }

            // No grid, no warp: the sparks fall back to screen-space dither.
            Shader.SetGlobalVector(WarpParamsId, Vector4.zero);
            DestroyAsset(warp);
            DestroyAsset(mesh);
        }

        protected override void OnUpdate()
        {
            var grid = SystemAPI.GetSingleton<Grid>();
            var gridEntity = SystemAPI.GetSingletonEntity<Grid>();
            if (mesh == null)
            {
                Build(grid);
            }

            var displacement = SystemAPI.GetBuffer<GridDisplacement>(gridEntity).Reinterpret<float2>().AsNativeArray();
            var web = default(WebTint);
            if (SystemAPI.TryGetSingleton<BossSpecial>(out var special) && special.WebBound)
            {
                var settings = SystemAPI.GetSingleton<BossSettings>();
                var cell = special.Web.Centre(grid);
                var centre = BossWeb.Point(grid, displacement, cell);
                // Continue scrolling the tint after the central knot has left the bottom row.
                centre.y += math.min(0, cell.y) * grid.Spacing;
                web = new WebTint(special, settings, centre, grid.Spacing);
            }

            SystemAPI.TryGetSingleton<MineBurst>(out var burst);
            var surface = new FillJob
            {
                Grid = grid,
                Web = web,
                Warning = Incoming(),
                Burst = burst,
                Displacement = displacement,
                Vertices = vertices,
            }.Schedule(vertices.Length, 64);
            var springs = new WarpJob
            {
                Displacement = displacement,
                Pixels = warp.GetPixelData<half2>(0),
            }.Schedule(grid.Count, 64);

            // Both uploads need their buffers this frame. Only the surface has extra vertices.
            JobHandle.CombineDependencies(surface, springs).Complete();
            warp.Apply(false);
            Shader.SetGlobalTexture(WarpTextureId, warp);
            Shader.SetGlobalVector(WarpParamsId, new Vector4(grid.Origin.x, grid.Origin.y - grid.Scroll, grid.Spacing, 1f));
            // Sparks and scars address the original grid. Only the dotted shader uses the finer scale.
            Shader.SetGlobalVector(WarpSizeId, new Vector4(grid.Columns, grid.Rows, grid.Columns * Subdivision, grid.Rows * Subdivision));

            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers);
            var material = SystemAPI.GetSingleton<GridMaterial>().Value.Value;
            Graphics.RenderMesh(new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, layer = Layer }, mesh, 0, Matrix4x4.identity);
            if (SystemAPI.TryGetSingleton<GridScarSettings>(out var scars) && scars.Visible && scars.Surface.IsValid())
            {
                Graphics.RenderMesh(new RenderParams(scars.Surface.Value) { shadowCastingMode = ShadowCastingMode.Off, layer = Layer }, mesh, 0, Matrix4x4.identity);
            }
        }

        internal static int2 SurfaceSize(in Grid grid)
        {
            return (new int2(grid.Columns, grid.Rows) - 1) * Subdivision + 1;
        }

        internal static float2 SurfaceOffset(int2 vertex, int columns, NativeArray<float2> displacement)
        {
            // Even coordinates reuse a spring. An odd coordinate bisects an edge. At the centre
            // of a square bisect the right-to-upper diagonal used by ScarMapping.
            var lower = vertex.y / Subdivision * columns + vertex.x / Subdivision;
            var right = lower + vertex.x % Subdivision;
            var upper = lower + vertex.y % Subdivision * columns;
            return (displacement[right] + displacement[upper]) * 0.5f;
        }

        internal static int[] Triangles(int2 size)
        {
            var indices = new int[(size.x - 1) * (size.y - 1) * 6];
            var next = 0;
            for (var row = 0; row + 1 < size.y; row++)
            {
                for (var column = 0; column + 1 < size.x; column++)
                {
                    var lower = row * size.x + column;
                    var upper = lower + size.x;
                    indices[next++] = lower;
                    indices[next++] = upper;
                    indices[next++] = lower + 1;
                    indices[next++] = lower + 1;
                    indices[next++] = upper;
                    indices[next++] = upper + 1;
                }
            }

            return indices;
        }

        private WarningTint Incoming()
        {
            if (SystemAPI.TryGetSingleton<GameState>(out var game) && game.BossIncoming &&
                SystemAPI.TryGetSingleton<BossStages>(out var stages) && SystemAPI.TryGetSingleton<Playfield>(out var field))
            {
                return new WarningTint(game.Stage, stages, field.HalfExtents);
            }

            return default;
        }

        private static void DestroyAsset(Object asset)
        {
            if (asset == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(asset);
            }
            else
            {
                Object.DestroyImmediate(asset);
            }
        }

        private void Build(in Grid grid)
        {
            var size = SurfaceSize(grid);
            vertices = new NativeArray<Vertex>(size.x * size.y, Allocator.Persistent);
            // One texel per grid point (x = column, y = row). Half floats filter bilinearly on WebGL 2
            // without extensions, so a lookup between points blends the four around it.
            warp = new Texture2D(grid.Columns, grid.Rows, TextureFormat.RGHalf, false, true)
            {
                name = "GridWarp",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            mesh = new Mesh
            {
                name = "Grid",
                hideFlags = HideFlags.HideAndDontSave,
                indexFormat = vertices.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertexBufferParams(vertices.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.SetIndices(Triangles(size), MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
        }

        internal readonly struct WarningTint
        {
            private readonly float2 scale;
            private readonly float3 tint;
            private readonly float phase;
            private readonly float mix;
            private readonly bool major;

            internal WarningTint(in BossStage stage, in BossStages settings, float2 halfExtents)
            {
                scale = 1f / math.max(0.01f, halfExtents);
                major = stage.Major;
                tint = major ? settings.MajorTint : settings.WarningTint;
                phase = stage.Warning * math.max(1f, settings.Sweeps);
                mix = math.smoothstep(0f, 0.1f, stage.Warning) * (1f - math.smoothstep(0.9f, 1f, stage.Warning));
            }

            internal float4 Color(float2 point, float4 original)
            {
                if (mix <= 0f)
                {
                    return original;
                }

                // The crest reaches the centre first. A second, narrower chevron marks a major.
                var p = point * scale;
                var along = phase - (1f - p.y) * 0.5f - (major ? math.abs(p.x) * 0.22f : p.x * p.x * 0.1f);
                var glow = Band(along, 0.32f);
                var edge = major ? Band(along - 0.18f, 0.055f) : 0f;
                var shade = tint * (0.075f + glow * glow) + edge * new float3(1.6f, 1.1f, 0.32f);
                return math.lerp(original, new float4(shade, original.w * (major ? 0.08f : 0.35f)), mix);
            }

            private static float Band(float centre, float width)
            {
                return 1f - math.smoothstep(0f, width, math.abs(math.frac(centre + 0.5f) - 0.5f));
            }
        }

        internal readonly struct WebTint
        {
            private readonly float2 centre;
            private readonly float3 tint;
            private readonly float start;
            private readonly float end;
            private readonly float charge;

            internal WebTint(in BossSpecial special, in BossSettings settings, float2 centre, float spacing)
            {
                this.centre = centre;
                tint = special.Active ? special.Tuning.WebTint : settings.Drive.Tint;
                var radius = special.Web.Radius(spacing, special.Tuning.WebRadius);
                start = radius - spacing;
                end = radius + spacing * math.max(0f, special.Tuning.WebFadeCells);
                charge = special.Charge;
            }

            internal float4 Color(float2 point, float brightness)
            {
                // Interpolation along each real spring carries the web colour beyond the last diagonal.
                var strength = charge > 0f ? charge * (1f - math.smoothstep(start, end, math.distance(point, centre))) : 0f;
                return new float4(tint * strength, brightness * (1f - strength));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Vertex
        {
            public float3 Position;
            public float4 Color;

            /// <summary>Mesh space: column across, row plus the scroll wraps up (the scar map repeats vertically).</summary>
            public float2 Uv;
        }

        [BurstCompile]
        private struct WarpJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float2> Displacement;
            [WriteOnly] public NativeArray<half2> Pixels;

            public void Execute(int index)
            {
                Pixels[index] = new half2(Displacement[index]);
            }
        }

        [BurstCompile]
        private struct FillJob : IJobParallelFor
        {
            public Grid Grid;
            public WebTint Web;
            public WarningTint Warning;
            public MineBurst Burst;
            [ReadOnly] public NativeArray<float2> Displacement;
            [WriteOnly] public NativeArray<Vertex> Vertices;

            public void Execute(int index)
            {
                var columns = SurfaceSize(Grid).x;
                var vertex = new int2(index % columns, index / columns);
                var cell = (float2)vertex / Subdivision;
                var offset = SurfaceOffset(vertex, Grid.Columns, Displacement);
                var position = Grid.Origin + cell * Grid.Spacing + offset - new float2(0f, Grid.Scroll);
                var brightness = 1f + Grid.GlowPerUnit * math.length(offset);
                Vertices[index] = new Vertex
                {
                    Position = new float3(position, Depth),
                    Color = Warning.Color(position, Web.Color(position, brightness)) * Visibility(position),
                    Uv = new float2(cell.x / Grid.Columns, (cell.y + Grid.Wraps) / Grid.Rows),
                };
            }

            private readonly float Visibility(float2 point)
            {
                var visibility = 1f;
                for (var i = 0; i < Burst.Centres.Length; i++)
                {
                    var age = Burst.Progress;
                    var distance = math.distance(point, Burst.Centres[i]);
                    var band = math.abs(distance - Burst.Front) / Burst.Radius;
                    var fade = math.smoothstep(0f, 1f, band);
                    visibility = math.min(visibility, math.lerp(fade, 1f, age));
                }

                return visibility;
            }
        }
    }
}
