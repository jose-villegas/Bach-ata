using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Effects
{
    /// <summary>
    /// Keeps the death-scar map: a render texture in the grid's mesh space. Each frame it fades the
    /// map a little, then paints this step's <see cref="ScarMark"/>s into it: every outline line,
    /// its ends mapped into mesh space through the warp of that exact frame
    /// (<see cref="ScarMapping"/>), so once the grid settles a shape keeps the stretch it was
    /// mapped with. The grid's surface shows the map with the same mesh-space dither as the
    /// sparks, so a scar dissolves cell by cell; a new death paints over at full strength. Once the
    /// last scar has faded, the fade and the surface draw stop until the next death
    /// (<see cref="GridScarSettings.Visible"/>).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(GridRenderSystem))]
    public partial class GridScarSystem : SystemBase
    {
        private const int DecayPass = 1;

        // A few frames past the last scar's fade, so its final step always lands.
        private const double FadeMargin = 0.1;

        private static readonly int ScarTextureId = Shader.PropertyToID("_GridScarTex");
        private static readonly int DecayId = Shader.PropertyToID("_Decay");
        private static readonly Matrix4x4 UvSpace = Matrix4x4.Ortho(0f, 1f, 0f, 1f, -1f, 1f);

        private readonly List<Vector3> linePositions = new();
        private readonly List<Color> lineColors = new();
        private readonly List<int> lineIndices = new();

        private RenderTexture front;
        private RenderTexture back;
        private Mesh lines;
        private CommandBuffer commands;
        private bool halfPrecision;
        private double aliveUntil;

        protected override void OnCreate()
        {
            RequireForUpdate<Grid>();
            RequireForUpdate<GridScarSettings>();
            RequireForUpdate<ScarMark>();
            RequireForUpdate<ScarLoop>();
        }

        protected override void OnDestroy()
        {
            commands?.Release();
            Release(front);
            Release(back);
            DestroyAsset(lines);
        }

        protected override void OnUpdate()
        {
            var grid = SystemAPI.GetSingleton<Grid>();
            var settings = SystemAPI.GetSingleton<GridScarSettings>();
            var paint = settings.Paint.Value;
            if (front == null)
            {
                Build(grid, settings);
            }

            var marks = SystemAPI.GetSingletonBuffer<ScarMark>();
            var loops = SystemAPI.GetSingletonBuffer<ScarLoop>();
            var now = SystemAPI.Time.ElapsedTime;
            foreach (var mark in marks)
            {
                aliveUntil = math.max(aliveUntil, now + mark.Life * settings.FadeSeconds + FadeMargin);
            }
            foreach (var loop in loops)
            {
                aliveUntil = math.max(aliveUntil, now + loop.Life * settings.FadeSeconds + FadeMargin);
            }

            // Nothing alive and nothing new: the map is all faded, so skip its fade and its surface.
            var visible = now <= aliveUntil;
            SetVisible(visible);
            if (!visible)
            {
                return;
            }

            commands.Clear();
            Fade(paint, settings.FadeSeconds);
            if (marks.Length > 0 || loops.Length > 0)
            {
                var displacement = SystemAPI.GetBuffer<GridDisplacement>(SystemAPI.GetSingletonEntity<Grid>()).Reinterpret<float2>().AsNativeArray();
                BuildLines(grid, settings.LineTexels, displacement, marks.AsNativeArray(), loops.AsNativeArray());
                marks.Clear();
                loops.Clear();
                commands.SetRenderTarget(front);
                // The command buffer adapts the projection to the target's API itself; adapting it here
                // too flips the map upside down on Direct3D.
                commands.SetViewProjectionMatrices(Matrix4x4.identity, UvSpace);
                commands.DrawMesh(lines, Matrix4x4.identity, paint, 0, 0);
            }

            Graphics.ExecuteCommandBuffer(commands);
            Shader.SetGlobalTexture(ScarTextureId, front);
        }

        private static void Release(RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                DestroyAsset(texture);
            }
        }

        // Edit mode can tear the world down too (live baking, tests), where Destroy isn't allowed.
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

        // Every line as a thin quad in UV space, drawn three times a row-period apart, so a line
        // across the vertical wrap is whole on both sides.
        private static void AddLine(List<Vector3> positions, List<Color> colors, List<int> indices, float2 from, float2 to, float2 halfWidth, Color color)
        {
            var along = math.normalizesafe((to - from) / halfWidth);
            var side = new float2(-along.y, along.x) * halfWidth;
            for (var shift = -1; shift <= 1; shift++)
            {
                var offset = new float2(0f, shift);
                var start = positions.Count;
                positions.Add(new Vector3(from.x - side.x, from.y - side.y + offset.y, 0f));
                positions.Add(new Vector3(from.x + side.x, from.y + side.y + offset.y, 0f));
                positions.Add(new Vector3(to.x - side.x, to.y - side.y + offset.y, 0f));
                positions.Add(new Vector3(to.x + side.x, to.y + side.y + offset.y, 0f));
                colors.Add(color);
                colors.Add(color);
                colors.Add(color);
                colors.Add(color);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 1);
                indices.Add(start + 1);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }
        }

        private void SetVisible(bool visible)
        {
            var settings = SystemAPI.GetSingletonRW<GridScarSettings>();
            settings.ValueRW.Visible = visible;
        }

        private void Build(in Grid grid, in GridScarSettings settings)
        {
            // Half floats fade smoothly; 8-bit channels can't hold the per-frame step, so they take bigger ones.
            halfPrecision = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            var format = halfPrecision ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            front = CreateMap(grid, settings.TexelsPerSquare, format);
            back = CreateMap(grid, settings.TexelsPerSquare, format);
            lines = new Mesh { name = "ScarLines", hideFlags = HideFlags.HideAndDontSave };
            lines.MarkDynamic();
            commands = new CommandBuffer { name = "Grid scars" };
            commands.SetRenderTarget(front);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.SetRenderTarget(back);
            commands.ClearRenderTarget(false, true, Color.clear);
            Graphics.ExecuteCommandBuffer(commands);
        }

        private static RenderTexture CreateMap(in Grid grid, int texelsPerSquare, RenderTextureFormat format)
        {
            var map = new RenderTexture(grid.Columns * texelsPerSquare, grid.Rows * texelsPerSquare, 0, format, RenderTextureReadWrite.Linear)
            {
                name = "GridScars",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapModeU = TextureWrapMode.Clamp,
                wrapModeV = TextureWrapMode.Repeat,
            };
            map.Create();
            return map;
        }

        // Ping-pong: the faded map becomes the front one, ready for this frame's paint.
        private void Fade(Material paint, float fadeSeconds)
        {
            var step = SystemAPI.Time.DeltaTime / fadeSeconds;
            paint.SetFloat(DecayId, halfPrecision ? step : math.max(step, 1.5f / 255f));
            commands.Blit(front, back, paint, DecayPass);
            (front, back) = (back, front);
        }

        private void BuildLines(in Grid grid, float lineTexels, NativeArray<float2> displacement, NativeArray<ScarMark> marks,
            NativeArray<ScarLoop> loops)
        {
            linePositions.Clear();
            lineColors.Clear();
            lineIndices.Clear();
            var halfWidth = new float2(lineTexels * 0.5f / front.width, lineTexels * 0.5f / front.height);
            var reach = ScarMapping.SearchReach(grid, displacement);
            foreach (var mark in marks)
            {
                // Alpha is the strength it's painted at: a longer life fades from higher up.
                var color = new Color(mark.Color.x, mark.Color.y, mark.Color.z, mark.Life);
                ref var segments = ref mark.Shape.Value.Segments;
                for (var i = 0; i < segments.Length; i++)
                {
                    // Off the grid, the map would wrap it onto a visible row: the segment is
                    // dropped whole (not clipped), so an outline straddling the edge loses a side.
                    if (ScarMapping.TryToMeshUv(grid, displacement, Place(mark, segments[i].xy), reach, out var from)
                        && ScarMapping.TryToMeshUv(grid, displacement, Place(mark, segments[i].zw), reach, out var to))
                    {
                        AddLine(linePositions, lineColors, lineIndices, from, to, halfWidth, color);
                    }
                }
            }

            foreach (var loop in loops)
            {
                Outline(grid, displacement, reach, halfWidth, loop);
            }

            lines.Clear();
            if (linePositions.Count > ushort.MaxValue && lines.indexFormat != IndexFormat.UInt32)
            {
                lines.indexFormat = IndexFormat.UInt32;
            }

            lines.SetVertices(linePositions);
            lines.SetColors(lineColors);
            lines.SetTriangles(lineIndices, 0, false);
            lines.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
        }

        private void Outline(in Grid grid, NativeArray<float2> displacement, int reach, float2 halfWidth, in ScarLoop loop)
        {
            var color = new Color(loop.Tint.x, loop.Tint.y, loop.Tint.z, loop.Life);
            var points = loop.Points;
            var visible = ScarMapping.TryToMeshUv(grid, displacement, points[points.Length - 1], reach, out var from);
            foreach (var point in points)
            {
                var next = ScarMapping.TryToMeshUv(grid, displacement, point, reach, out var to);
                if (visible && next)
                {
                    AddLine(linePositions, lineColors, lineIndices, from, to, halfWidth, color);
                }

                from = to;
                visible = next;
            }
        }

        // A local outline point where the enemy was when it died.
        private static float2 Place(in ScarMark mark, float2 local)
        {
            return mark.Position + math.rotate(mark.Rotation, new float3(local * mark.Scale, 0f)).xy;
        }
    }
}
