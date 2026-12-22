// Dotted grid and solid shockwave: web colour in RGB, remaining grid brightness in alpha, plus
// the colour of whatever is drawn near each point (GlowCapture's texture; a blurrier mip is a
// wider glow). Added on top of what's behind, so it all glows through Bloom. WebGL 2 safe.
Shader "BachAta/GridLines"
{
    Properties
    {
        [HDR] _Tint ("Tint", Color) = (0.12, 0.18, 0.6, 1)
        _GlowStrength ("Glow Strength", Float) = 0.6
        _GlowMip ("Glow Radius (mip level)", Range(0, 6)) = 2
        _Spread ("Wide glow strength", Range(0, 3)) = 0
        [Toggle(_DOTTED_GRID)] _Dotted ("Dotted surface", Float) = 0
        [IntRange] _Divisions ("Dot intervals per square", Range(2, 12)) = 4
        _FillLight ("Interior dot brightness", Range(0, 1)) = 0.36
        _LineLight ("Connecting line brightness", Range(0, 1)) = 0.64
        _JointLight ("Intersection brightness", Range(1, 3)) = 1.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-100" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma shader_feature_local _DOTTED_GRID
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _GlowStrength;
                half _GlowMip;
                half _Spread;
                float _Divisions;
                half _FillLight;
                half _LineLight;
                half _JointLight;
            CBUFFER_END

            // Globals set by GlowCapture: the captured sprites and the world rect they cover (min xy, size).
            TEXTURE2D(_GlowCaptureTex);
            SAMPLER(sampler_GlowCaptureTex);
            float4 _GlowCaptureRect;
            float4 _GridWarpSize;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                #if defined(_DOTTED_GRID)
                    float2 uv : TEXCOORD0;
                #endif
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                #if defined(_DOTTED_GRID)
                    float2 cell : TEXCOORD0;
                #endif
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                #if defined(_DOTTED_GRID)
                    // Snap before interpolation: the scar UVs include whole rows of scroll.
                    output.cell = round(input.uv * _GridWarpSize.zw);
                #endif

                float2 uv = (positionWS.xy - _GlowCaptureRect.xy) / max(_GlowCaptureRect.zw, 1e-4);
                half3 glow = SAMPLE_TEXTURE2D_LOD(_GlowCaptureTex, sampler_GlowCaptureTex, uv, _GlowMip).rgb;
                #if defined(_DOTTED_GRID)
                    // Pick up whole plates between grid vertices. Keep the sharper local colour
                    // at the rim so adjoining weapons still light the grid in their own hues.
                    half3 wide = SAMPLE_TEXTURE2D_LOD(_GlowCaptureTex, sampler_GlowCaptureTex, uv, _GlowMip + 1.6h).rgb;
                    half peak = max(glow.r, max(glow.g, glow.b));
                    glow += wide * _Spread * saturate(1.0h - peak);
                #endif
                half3 gridColor = input.color.rgb + input.color.a * _Tint.rgb;
                output.color = half4(gridColor + glow * _GlowStrength, _Tint.a);
                return output;
            }

            #if defined(_DOTTED_GRID)
            half Pattern(float2 cell)
            {
                // In dot intervals, the nearest dot sits on zero, one or two cell boundaries.
                float2 edge = abs(frac(cell + 0.5) - 0.5) * _Divisions;
                float2 delta = edge - floor(edge + 0.5);
                float nearest = min(edge.x, edge.y);
                half border = 1.0h - step(0.5, nearest);
                half joint = 1.0h - step(0.5, max(edge.x, edge.y));
                half light = lerp(lerp(_FillLight, 1.0h, border), _JointLight, joint);

                // Derive the footprint before wrapping so dots stay smooth across cell seams.
                float2 pixel = max(fwidth(cell) * _Divisions, 1e-4);
                float width = max(pixel.x, pixel.y);
                // Keep intersections stronger than the connecting lines even at phone resolution.
                float radius = max(0.10 + 0.055 * border + 0.07 * joint,
                    (0.50 + 0.05 * border + 0.11 * joint) * width);
                float dotMask = 1.0 - smoothstep(radius - 0.67 * width, radius + 0.67 * width, length(delta));
                float2 distancePx = edge / pixel;
                float connection = saturate(1.12 - min(distancePx.x, distancePx.y));
                // Fade the dots as a vortex compresses the space between them below two pixels.
                return max(connection * _LineLight, dotMask * light * saturate(2.15 - 3.5 * width));
            }
            #endif

            half4 Fragment(Varyings input) : SV_Target
            {
                #if defined(_DOTTED_GRID)
                    return input.color * Pattern(input.cell);
                #else
                    return input.color;
                #endif
            }
            ENDHLSL
        }
    }
}
