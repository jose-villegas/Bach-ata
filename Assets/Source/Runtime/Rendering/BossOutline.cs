using BachAta.Bosses;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Rendering
{
    internal readonly struct BossOutline
    {
        internal const float Padding = 1.18f;
        private const int Size = 128;
        private readonly float radial;
        private readonly float curvature;
        private readonly float peak;
        private readonly float2 aspect;
        internal int Order { get; }

        internal BossOutline(uint seed, in BossModule module)
        {
            var random = new Unity.Mathematics.Random(math.hash(new uint2(seed, 2)) | 1u);
            Order = random.NextInt(module.Symmetry.x, module.Symmetry.y + 1);
            radial = random.NextFloat(module.Radial.x, module.Radial.y);
            curvature = random.NextFloat(module.Curvature.x, module.Curvature.y);
            aspect = module.Aspect;
            // Equal sine and cosine exponents put the maximum on an axis or halfway between axes.
            peak = math.max(1f, math.pow(2f, (0.5f * curvature - 1f) / radial));
        }

        internal float Radius(float angle)
        {
            math.sincos(angle * Order * 0.25f, out var s, out var c);
            var sum = math.pow(math.abs(c), curvature) + math.pow(math.abs(s), curvature);
            return math.pow(sum, -1f / radial) / peak;
        }

        // Rasterize once per role and seed. All copies use the same unlit, additive quad.
        internal Texture2D Texture()
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = texture.GetPixelData<Color32>(0);
            for (var i = 0; i < pixels.Length; i++)
            {
                var p = ((new float2(i % Size, i / Size) + 0.5f) * (2f / Size) - 1f) * Padding / aspect;
                var d = math.length(p) - Radius(math.atan2(p.x, -p.y));
                var line = 1f - math.smoothstep(0.048f, 0.1f, math.abs(d));
                var glow = 0.36f * math.exp(-10f * math.abs(d));
                var opacity = math.saturate(line + glow + (d < 0f ? 0.11f : 0f));
                pixels[i] = new Color32(255, 255, 255, (byte)(255f * opacity));
            }

            texture.Apply(true, true);
            return texture;
        }
    }
}
