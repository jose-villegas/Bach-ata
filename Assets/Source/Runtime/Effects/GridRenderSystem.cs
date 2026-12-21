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
    /// Draws the grid as one line mesh in one call. Each frame a Burst job writes every point's
    /// position (rest + displacement, scrolled) and a brightness that rises with displacement, so
    /// ripples glow through Bloom. Topology and indices are built once. The same job writes every
    /// point's displacement into a small half-float texture, published as <c>_GridWarpTex</c> with
    /// the grid's scrolled origin and spacing: the space the sparks' dither lives in, so their
    /// pattern bends with the grid. A second submesh of triangles over the same points, with UVs in
    /// mesh space, shows the death-scar map (<see cref="GridScarSystem"/>).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class GridRenderSystem : SystemBase
    {
        /// <summary>The grid's own render layer, so the glow capture can skip it (no feedback).</summary>
        public const int Layer = 27;

        // Behind every sprite (they sit near z = 0; the camera looks down +z).
        private const float Depth = 5f;

        private static readonly int WarpTextureId = Shader.PropertyToID("_GridWarpTex");
        private static readonly int WarpParamsId = Shader.PropertyToID("_GridWarpParams");
        private static readonly int WarpSizeId = Shader.PropertyToID("_GridWarpSize");

        private Mesh mesh;
        private NativeArray<Vertex> vertices;
        private NativeArray<half2> warpPixels;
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

            if (warpPixels.IsCreated)
            {
                warpPixels.Dispose();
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
            new FillJob
            {
                Grid = grid,
                Web = web,
                Warning = Incoming(),
                Burst = burst,
                Displacement = displacement,
                Vertices = vertices,
                Warp = warpPixels,
            }.Schedule(grid.Count, 64).Complete();

            warp.SetPixelData(warpPixels, 0);
            warp.Apply(false);
            Shader.SetGlobalTexture(WarpTextureId, warp);
            Shader.SetGlobalVector(WarpParamsId, new Vector4(grid.Origin.x, grid.Origin.y - grid.Scroll, grid.Spacing, 1f));
            Shader.SetGlobalVector(WarpSizeId, new Vector4(grid.Columns, grid.Rows, 0f, 0f));

            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, 0,
                MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers);
            var material = SystemAPI.GetSingleton<GridMaterial>().Value.Value;
            Graphics.RenderMesh(new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, layer = Layer }, mesh, 0, Matrix4x4.identity);
            if (SystemAPI.TryGetSingleton<GridScarSettings>(out var scars) && scars.Visible && scars.Surface.IsValid())
            {
                Graphics.RenderMesh(new RenderParams(scars.Surface.Value) { shadowCastingMode = ShadowCastingMode.Off, layer = Layer }, mesh, 1, Matrix4x4.identity);
            }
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
            vertices = new NativeArray<Vertex>(grid.Count, Allocator.Persistent);
            warpPixels = new NativeArray<half2>(grid.Count, Allocator.Persistent);

            // One texel per grid point (x = column, y = row). Half floats filter bilinearly on WebGL 2
            // without extensions, so a lookup between points blends the four around it.
            warp = new Texture2D(grid.Columns, grid.Rows, TextureFormat.RGHalf, false, true)
            {
                name = "GridWarp",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            mesh = new Mesh { name = "Grid", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertexBufferParams(grid.Count,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.subMeshCount = 2;
            mesh.SetIndices(Lines(grid), MeshTopology.Lines, 0, false);
            mesh.SetIndices(Triangles(grid), MeshTopology.Triangles, 1, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
        }

        // Every point joins its right and upper neighbour.
        private static int[] Lines(in Grid grid)
        {
            var indices = new System.Collections.Generic.List<int>(grid.Count * 4);
            for (var row = 0; row < grid.Rows; row++)
            {
                for (var column = 0; column < grid.Columns; column++)
                {
                    var index = row * grid.Columns + column;
                    if (column + 1 < grid.Columns)
                    {
                        indices.Add(index);
                        indices.Add(index + 1);
                    }

                    if (row + 1 < grid.Rows)
                    {
                        indices.Add(index);
                        indices.Add(index + grid.Columns);
                    }
                }
            }

            return indices.ToArray();
        }

        // Two triangles per grid square: the surface the scar map is shown on.
        private static int[] Triangles(in Grid grid)
        {
            var indices = new System.Collections.Generic.List<int>((grid.Columns - 1) * (grid.Rows - 1) * 6);
            for (var row = 0; row + 1 < grid.Rows; row++)
            {
                for (var column = 0; column + 1 < grid.Columns; column++)
                {
                    var index = row * grid.Columns + column;
                    indices.Add(index);
                    indices.Add(index + grid.Columns);
                    indices.Add(index + 1);
                    indices.Add(index + 1);
                    indices.Add(index + grid.Columns);
                    indices.Add(index + grid.Columns + 1);
                }
            }

            return indices.ToArray();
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
        private struct FillJob : IJobParallelFor
        {
            public Grid Grid;
            public WebTint Web;
            public WarningTint Warning;
            public MineBurst Burst;
            [ReadOnly] public NativeArray<float2> Displacement;
            [WriteOnly] public NativeArray<Vertex> Vertices;
            [WriteOnly] public NativeArray<half2> Warp;

            public void Execute(int index)
            {
                var offset = Displacement[index];
                var position = Grid.Rest(index) + offset - new float2(0f, Grid.Scroll);
                var brightness = 1f + Grid.GlowPerUnit * math.length(offset);
                Vertices[index] = new Vertex
                {
                    Position = new float3(position, Depth),
                    Color = Warning.Color(position, Web.Color(position, brightness)) * Visibility(position),
                    Uv = new float2((float)(index % Grid.Columns) / Grid.Columns, (float)(index / Grid.Columns + Grid.Wraps) / Grid.Rows),
                };
                Warp[index] = new half2(offset);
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
