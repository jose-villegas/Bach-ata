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
        internal static readonly float2 Padding = new(1.28f, 1.68f);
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

        internal Color32 Paint(float2 p)
        {
            // Narrow links need proportionally more ink to keep a solid rim when minified.
            var width = kind switch
            {
                PlateKind.Mantle => 0.046f,
                PlateKind.Spar => 0.134f,
                PlateKind.Arm => 0.10f,
                PlateKind.Blade => 0.092f,
                _ => 0.082f,
            };
            var distance = Distance(p);
            var across = (distance - 1f) / width;
            var t = math.abs(across);
            var line = 1f - math.smoothstep(1.22f, 1.99f, t);
            var glow = 1f - math.smoothstep(0f, 3.5f, t);
            var alpha = math.saturate(line + glow * 0.24f);
            // Bake the contour normal and signed bevel position once. The shader lights each
            // rotated copy independently, without a second texture or any change to coverage.
            var normal = t < 3.5f ? Normal(p, distance) : float2.zero;
            var rg = (normal * 0.5f + 0.5f) * 255f;
            var bevel = math.saturate(0.5f + across * 0.25f);
            return new Color32((byte)rg.x, (byte)rg.y, (byte)(255f * bevel), (byte)(255f * alpha));
        }

        private float2 Normal(float2 p, float distance)
        {
            const float step = 0.001f;
            var gradient = new float2(Distance(p + new float2(step, 0f)), Distance(p + new float2(0f, step))) - distance;
            return math.normalizesafe(gradient * Padding);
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
