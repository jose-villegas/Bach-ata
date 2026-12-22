using BachAta.Bosses;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Rendering
{
    internal readonly struct BossOutline
    {
        internal const float Padding = 1.72f;
        private const int Size = 128;
        private readonly float radial;
        private readonly float curvature;
        private readonly float peak;
        private readonly float2 aspect;
        private readonly float neck;
        private readonly float flare;
        private readonly float curl;
        private readonly float bend;
        private readonly bool small;
        internal int Order { get; }

        internal BossOutline(uint seed, in BossModule module)
        {
            var random = new Unity.Mathematics.Random(math.hash(new uint2(seed, 2)) | 1u);
            this = new BossOutline(random.NextInt(module.Symmetry.x, module.Symmetry.y + 1),
                random.NextFloat(module.Radial.x, module.Radial.y),
                random.NextFloat(module.Curvature.x, module.Curvature.y), module.Aspect);
            neck = module.Neck;
            flare = module.Flare;
            curl = module.Curl * random.NextFloat(0.72f, 1.12f);
            bend = module.Bend * random.NextFloat(0.75f, 1.12f);
        }

        internal BossOutline(int order, float radial, float curvature, float2 aspect)
        {
            this = default;
            Order = order;
            this.radial = radial;
            this.curvature = curvature;
            this.aspect = aspect;
            // Equal sine and cosine exponents put the maximum on an axis or halfway between axes.
            peak = math.max(1f, math.pow(2f, (0.5f * curvature - 1f) / radial));
        }

        private BossOutline(in BossOutline pod)
        {
            this = pod;
            neck = 0f;
            small = true;
        }

        internal BossOutline Offspring()
        {
            return new BossOutline(this);
        }

        // Local +X grows away from the parent. Curl the lobes around the hitbox, then join
        // the two trailing edges to the spar with a smooth union instead of closing a badge.
        internal float Distance(float2 point)
        {
            var p = point / aspect;
            p.y = (p.y - bend * math.pow(math.max(0f, p.x), 2f)) / math.max(0.3f, 1f + flare * p.x);
            var r = math.length(p);
            var d = r - Radius(math.atan2(p.y, p.x) + curl * (r - 1f));
            if (neck <= 0f || point.x >= 0f)
            {
                return d;
            }

            var stem = math.abs(point.y) - neck * (1f - 0.46f * math.smoothstep(0.85f, 1.56f, -point.x));
            var blend = math.max(0.32f - math.abs(d - stem), 0f);
            return math.min(d, stem) - blend * blend / 1.28f;
        }

        internal Color32 Paint(float2 point)
        {
            var d = math.abs(Distance(point));
            // Leave room between the two sides of the neck even on the narrowest attachment.
            var stem = neck > 0f ? math.smoothstep(0.85f, 1.25f, -point.x) : 0f;
            var width = small ? 0.16f : math.lerp(0.12f, 0.085f, stem);
            var line = 1f - math.smoothstep(width - 0.028f, width + 0.028f, d);
            var glow = 0.36f * math.exp(-10f * d);
            var fade = neck > 0f ? 1f - math.smoothstep(1.32f, 1.62f, -point.x) : 1f;
            var opacity = math.saturate(line + glow) * fade;
            return new Color32(255, 255, 255, (byte)(255f * opacity));
        }

        internal float Radius(float angle)
        {
            math.sincos(angle * Order * 0.25f, out var s, out var c);
            var sum = math.pow(math.abs(c), curvature) + math.pow(math.abs(s), curvature);
            return math.pow(sum, -1f / radial) / peak;
        }

        // Invert the curl and local deformation in Distance to trace the detached lobe.
        internal float2 Point(float angle)
        {
            var radius = Radius(angle);
            math.sincos(angle - curl * (radius - 1f), out var s, out var c);
            var p = new float2(c, s) * radius;
            p.y = p.y * math.max(.3f, 1f + flare * p.x) + bend * math.pow(math.max(0f, p.x), 2f);
            return p * aspect;
        }

        // Rasterize once per role and seed. All copies share the same unlit quad.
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
                var p = ((new float2(i % Size, i / Size) + 0.5f) * (2f / Size) - 1f) * Padding;
                pixels[i] = Paint(p);
            }

            texture.Apply(true, true);
            return texture;
        }
    }
}
