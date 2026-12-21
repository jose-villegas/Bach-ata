using BachAta.Bosses;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Rendering
{
    internal readonly struct BossPlateShape
    {
        private const int Size = 128;
        internal static readonly float2 Padding = new(1.14f, 1.68f);
        private readonly BossOutline outline;
        private readonly float taper;
        private readonly float bend;
        private readonly PlateKind kind;
        internal readonly float Width;

        internal BossPlateShape(uint seed, PlateKind kind, in PlateProfile profile)
        {
            var sample = new PlateSample(seed, kind, profile);
            outline = new BossOutline(sample.Order, sample.Radial, sample.Curvature, 1f);
            taper = sample.Taper;
            bend = sample.Bend;
            Width = sample.Width;
            this.kind = kind;
        }

        // Sweep the centreline and narrow the tip in local space, preserving both attachment points.
        internal float Distance(float2 p)
        {
            p.y = (p.y - bend * (1f - p.x * p.x)) / (1f - taper * p.x);
            return math.length(p) / outline.Radius(math.atan2(p.y, p.x));
        }

        internal float2 Point(float angle)
        {
            var p = outline.Point(angle);
            p.y = p.y * (1f - taper * p.x) + bend * (1f - p.x * p.x);
            return p;
        }

        internal Texture2D Texture()
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            new PaintJob { Shape = this, Pixels = texture.GetPixelData<Color32>(0) }.Run(Size * Size);
            texture.Apply(true, true);
            return texture;
        }

        // A second, offset contour shows only along the far edge. The centre stays transparent.
        internal Color32 Paint(float2 p)
        {
            var d = Distance(p);
            var width = kind switch
            {
                PlateKind.Mantle => 0.041f,
                PlateKind.Spar => 0.12f,
                PlateKind.Arm => 0.09f,
                PlateKind.Blade => 0.082f,
                _ => 0.073f,
            };
            var rim = Stroke(d, width);
            var far = Stroke(Distance(p + new float2(0f, 0.19f)), width) * math.smoothstep(1f, 1.14f, d);
            var brightness = math.lerp(0.8f, 1f, math.saturate(0.5f + 0.45f * p.y - 0.2f * p.x));
            var alpha = math.saturate(rim * brightness + far * 0.38f);
            return new Color32(255, 255, 255, (byte)(255f * alpha));
        }

        private static float Stroke(float distance, float width)
        {
            var t = math.abs(distance - 1f) / width;
            var line = 1f - math.smoothstep(0.38f, 1.15f, t);
            var glow = 1f - math.smoothstep(0f, 3.5f, t);
            return line + glow * 0.24f;
        }

        [BurstCompile]
        private struct PaintJob : IJobParallelFor
        {
            public BossPlateShape Shape;
            [WriteOnly] public NativeArray<Color32> Pixels;

            public void Execute(int i)
            {
                var p = ((new float2(i % Size, i / Size) + 0.5f) * (2f / Size) - 1f) * Padding;
                Pixels[i] = Shape.Paint(p);
            }
        }
    }
}
