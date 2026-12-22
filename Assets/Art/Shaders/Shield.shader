// The player's shield: the ship's outline some way out from the ship, drawn from the ship's
// polygon as a distance field (no texture), each level thicker. A glitch runs over it: slices of
// it jump sideways now and then, its colours split, static flecks it, it flickers and a scanline
// rolls through, all of it worse for a moment after a hit. Inside the outline a faint, tight grid
// covers the ship, glitches running along its rows: it covers it all while the shield holds the most
// its level allows, and as it runs down its inner edge draws back from the centre toward the outline,
// until with _Bare of that most left only the outline remains. Its colour stays _BaseColor until it
// runs low, then jumps through the danger colours: _WarnColor at _Warn of the most left,
// _AlarmColor at _Alarm, and _LowColor at _Bare, where only the outline is left; at each step it
// also fades, an ordered dither keeping fewer of its pixels (_WarnKeep, _AlarmKeep, _LowKeep). Drawn by ShieldRenderSystem on one quad
// around the ship, which sets _Level, _Left and _HitAge. WebGL 2 safe.
Shader "BachAta/Shield"
{
    Properties
    {
        [MainColor][HDR] _BaseColor ("Color", Color) = (0.6, 1.6, 2.6, 1)
        [HDR] _WarnColor ("Color Running Low", Color) = (2.4, 1.9, 0.35, 1)
        [HDR] _AlarmColor ("Color Nearly Out", Color) = (2.8, 1.15, 0.22, 1)
        [HDR] _LowColor ("Color Running Out", Color) = (2.8, 0.55, 0.15, 1)
        _Warn ("Running Low Below (of its most)", Range(0, 1)) = 0.3
        _Alarm ("Nearly Out Below (of its most)", Range(0, 1)) = 0.2
        _WarnKeep ("Pixels Kept Running Low", Range(0, 1)) = 0.75
        _AlarmKeep ("Pixels Kept Nearly Out", Range(0, 1)) = 0.5
        _LowKeep ("Pixels Kept Running Out", Range(0, 1)) = 0.3125
        _ShipScale ("Ship Quad / Shield Quad", Range(0.1, 1)) = 0.6
        _Offset ("Distance from the Ship (ship quads)", Range(0, 0.4)) = 0.26
        _Thickness ("Thickness per Level (ship quads)", Range(0, 0.05)) = 0.0192
        _Glow ("Glow", Range(0, 2)) = 0.5
        _GlowWidth ("Glow Width (ship quads)", Range(0.005, 0.2)) = 0.04
        _Slices ("Glitch Slices", Range(2, 64)) = 18
        _GlitchRate ("Glitch Steps per Second", Range(1, 60)) = 14
        _GlitchChance ("Glitch Chance per Slice", Range(0, 1)) = 0.08
        _GlitchShift ("Glitch Shift (ship quads)", Range(0, 0.2)) = 0.05
        _Split ("Colour Split (ship quads)", Range(0, 0.05)) = 0.012
        _Static ("Static Flecks", Range(0, 1)) = 0.5
        _Flicker ("Flicker", Range(0, 1)) = 0.25
        _HitTime ("Seconds a Hit Glitches", Range(0.01, 1)) = 0.3
        _Bare ("Outline Only Below (of its most)", Range(0, 0.5)) = 0.1
        _GridSize ("Grid Cell (ship quads)", Range(0.01, 0.1)) = 0.035
        _Haze ("Cover Haze", Range(0, 0.5)) = 0.05
        _GridLight ("Grid Lines", Range(0, 1)) = 0.16
        _RunLight ("Running Glitches", Range(0, 2)) = 0.45
        _RunChance ("Rows Running", Range(0, 1)) = 0.3
        _Front ("Cover's Inner Edge", Range(0, 2)) = 0.5
        _Level ("Level", Float) = 1
        _Left ("Of Its Most Left", Float) = 1
        _HitAge ("Seconds Since a Hit", Float) = 100
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-5" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _WarnColor;
                half4 _AlarmColor;
                half4 _LowColor;
                float _Warn;
                float _Alarm;
                float _WarnKeep;
                float _AlarmKeep;
                float _LowKeep;
                float _ShipScale;
                float _Offset;
                float _Thickness;
                half _Glow;
                float _GlowWidth;
                float _Slices;
                float _GlitchRate;
                float _GlitchChance;
                float _GlitchShift;
                float _Split;
                half _Static;
                half _Flicker;
                float _HitTime;
                float _Bare;
                float _GridSize;
                half _Haze;
                half _GridLight;
                half _RunLight;
                float _RunChance;
                half _Front;
                float _Level;
                float _Left;
                float _HitAge;
            CBUFFER_END

            // The centre of the ship sprite's neon line, in its quad's space, clockwise from the nose.
            static const float2 Ship[4] =
            {
                float2(0.0, 0.34),
                float2(0.30, -0.27),
                float2(0.0, -0.22),
                float2(-0.30, -0.27),
            };

            // A 4x4 ordered dither: the share of pixels at or under each threshold is even across the screen.
            static const float Bayer[16] =
            {
                0.0 / 16.0, 8.0 / 16.0, 2.0 / 16.0, 10.0 / 16.0,
                12.0 / 16.0, 4.0 / 16.0, 14.0 / 16.0, 6.0 / 16.0,
                3.0 / 16.0, 11.0 / 16.0, 1.0 / 16.0, 9.0 / 16.0,
                15.0 / 16.0, 7.0 / 16.0, 13.0 / 16.0, 5.0 / 16.0,
            };

            // About the point deepest inside the ship, where a full cover reaches to.
            static const float2 Core = float2(0.0, -0.05);

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Signed distance to the ship's polygon, negative inside (Inigo Quilez's sdPolygon).
            float ShipDistance(float2 p)
            {
                float d = dot(p - Ship[0], p - Ship[0]);
                float s = 1.0;
                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    int j = i == 0 ? 3 : i - 1;
                    float2 e = Ship[j] - Ship[i];
                    float2 w = p - Ship[i];
                    float2 b = w - e * saturate(dot(w, e) / dot(e, e));
                    d = min(d, dot(b, b));
                    bool3 c = bool3(p.y >= Ship[i].y, p.y < Ship[j].y, e.x * w.y > e.y * w.x);
                    if (all(c) || !any(c))
                    {
                        s = -s;
                    }
                }

                return s * sqrt(d);
            }

            // How much a point this far from the ship lights: the band's core, then its glow.
            float Band(float d, float halfWidth, float aa)
            {
                float edge = abs(d - _Offset) - halfWidth;
                float core = 1.0 - smoothstep(-aa, aa, edge);
                float glow = _Glow * exp(-max(edge, 0.0) / _GlowWidth);
                return core + glow * (1.0 - core);
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 p = (input.uv - 0.5) / _ShipScale;
                float aa = fwidth(input.uv.x) / _ShipScale;
                float hit = saturate(1.0 - _HitAge / _HitTime);
                float time = _Time.y;
                float tick = floor(time * _GlitchRate * (1.0 + 2.0 * hit));

                // A few horizontal slices jump sideways each tick, more of them just after a hit.
                float slice = floor(input.uv.y * _Slices);
                float jumps = step(1.0 - saturate(_GlitchChance + 0.5 * hit), Hash(float2(slice, tick)));
                p.x += jumps * (Hash(float2(slice + 17.0, tick)) - 0.5) * 2.0 * _GlitchShift * (1.0 + hit);

                float halfWidth = 0.5 * _Thickness * max(_Level, 1.0);
                float split = _Split * (1.0 + 3.0 * hit);
                float green = ShipDistance(p);
                float3 lit = float3(
                    Band(ShipDistance(p + float2(split, 0.0)), halfWidth, aa),
                    Band(green, halfWidth, aa),
                    Band(ShipDistance(p - float2(split, 0.0)), halfWidth, aa));
                // Only the rim masks the grid. The animated field inside still adds light over the ship.
                half rim = saturate(lit.g);

                // Static: specks near the band, flickering on and off with the ticks.
                float speck = step(0.985 - 0.05 * hit, Hash(floor(input.uv * 90.0) + tick));
                lit += _Static * speck * exp(-abs(green - _Offset) / 0.06);

                // The cover: from the outline inward, as far as the level left reaches.
                float depth = _Offset - green;
                float left = saturate((_Left - _Bare) / max(1.0 - _Bare, 1e-4));
                float reach = left * (_Offset - ShipDistance(Core));
                float inside = smoothstep(-aa, aa, depth) * (1.0 - smoothstep(reach - aa, reach + aa, depth));

                // A tight grid, and along a few of its rows a glitch running across, its cells lit
                // behind it; now and then a cell flashes, more of them just after a hit.
                float2 cellAt = p / _GridSize;
                float2 cell = floor(cellAt);
                float2 fromLine = 0.5 - abs(frac(cellAt) - 0.5);
                float2 lines = 1.0 - smoothstep(0.0, fwidth(cellAt) * 1.5, fromLine);
                float running = step(1.0 - _RunChance, Hash(float2(cell.y, floor(time * 2.0))));
                float runner = (frac(Hash(float2(cell.y, 5.0)) + time * (0.8 + Hash(float2(cell.y, 9.0)))) * 2.0 - 1.0) / _ShipScale;
                float behind = runner - (cell.x + 0.5) * _GridSize;
                float run = running * step(0.0, behind) * exp(-behind / (4.0 * _GridSize));
                float flash = step(0.985 - 0.1 * hit, Hash(cell + tick));
                float front = exp(-abs(depth - reach) / 0.012) * saturate(reach / 0.02) * step(depth, reach + aa);
                lit += inside * (_Haze + _GridLight * max(lines.x, lines.y) + _RunLight * max(run, flash)) + _Front * front * smoothstep(-aa, aa, depth);

                float flicker = 1.0 - _Flicker * Hash(float2(floor(time * 30.0), 3.1));
                float scan = 0.85 + 0.15 * sin(input.uv.y * 220.0 - time * 30.0);
                // Steps, not a blend: each says how close the level is to going.
                half3 colour = _BaseColor.rgb;
                colour = lerp(colour, _WarnColor.rgb, step(_Left, _Warn));
                colour = lerp(colour, _AlarmColor.rgb, step(_Left, _Alarm));
                colour = lerp(colour, _LowColor.rgb, step(_Left, _Bare));

                // Fainter with each step too: a dither keeps fewer of its pixels.
                float keep = 1.0;
                keep = lerp(keep, _WarnKeep, step(_Left, _Warn));
                keep = lerp(keep, _AlarmKeep, step(_Left, _Alarm));
                keep = lerp(keep, _LowKeep, step(_Left, _Bare));
                uint2 pixel = uint2(input.positionCS.xy) & 3u;
                half visible = step(Bayer[pixel.y * 4u + pixel.x], keep - 1e-4);
                return half4(colour * lit * flicker * scan * (1.0 + hit), rim) * visible;
            }
            ENDHLSL
        }
    }
}
