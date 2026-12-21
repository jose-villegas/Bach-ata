using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Rendering
{
    internal readonly struct BossCoreRing
    {
        internal const int Count = 3;
        private const int Resolution = 64;
        private const float Padding = 1.32f;
        internal readonly float Degrees;
        internal readonly float2 Size;

        internal BossCoreRing(int index, float radius, float phase)
        {
            // Stagger the tilts so one band stays open as another turns edge-on.
            var turn = phase * 2f * math.PI;
            var tilt = 0.66f + 0.3f * math.sin(2f * turn + index * (2f * math.PI / Count));
            var orbit = radius * (0.75f - 0.2f * index);
            Degrees = index * 60f + math.degrees(index == 1 ? -turn : turn);
            Size = new float2(1f, tilt) * (2f * orbit * Padding);
        }

        internal static Texture2D Texture()
        {
            var texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, true, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = texture.GetPixelData<Color32>(0);
            for (var i = 0; i < pixels.Length; i++)
            {
                var p = (new float2(i % Resolution, i / Resolution) + 0.5f) * (2f / Resolution) - 1f;
                pixels[i] = Paint(p * Padding);
            }

            texture.Apply(true, true);
            return texture;
        }

        internal static Color32 Paint(float2 point)
        {
            // The highlight travels with the near edge even when the rings cross.
            var near = math.saturate(0.5f - 0.5f * point.y);
            var radius = math.length(point);
            var d = math.abs(radius - 1f);
            var line = 1f - math.smoothstep(0.045f, 0.125f, d);
            var glow = 0.32f * (1f - math.smoothstep(0f, 0.31f, d));
            var centre = 1f - math.smoothstep(0.06f, 0.34f, radius);
            var alpha = centre + math.saturate(line + glow) * math.lerp(0.55f, 1f, near);
            var light = math.max(near, centre);
            return new Color32(255, (byte)(45f + 210f * light * light), (byte)(255f - 96f * near), (byte)(255f * alpha));
        }
    }
}
