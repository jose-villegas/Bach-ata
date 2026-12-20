// Additive sprite with ordered-dither transparency: instead of blending, pixels are kept or
// dropped against a coarse 4x4 Bayer pattern, so a spark reads as a chunky, see-through streak
// that fades toward its tail (uv.x = 0; sparks fly toward +x). Instanced for
// InstancedSpriteRenderSystem. WebGL 2 safe.
//
// The dither lives in the warped grid's own space (its column, row parameterisation), the way a
// screen-space dither lives in screen space: each grid square holds _CellsPerSquare cells a side.
// A pixel's grid coordinates come from inverting the warp (which rest point, displaced by
// GridRenderSystem's _GridWarpTex, lands here), so when the grid ripples the pattern bends and
// stretches with it, and it scrolls with the grid. That's worked out per corner and interpolated
// across the quad, not per pixel: a riding corner's rest point is simply where it was before the
// ride, and a spark is small enough that linear matches the grid's bilinear warp.
// The quad's corners also ride the displacement (_RideWarp). Without a grid it falls back to
// screen-space cells.
Shader "BachAta/DitheredSprite"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor][HDR] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.6
        _TailOpacity ("Tail Opacity", Range(0, 1)) = 0.1
        _DitherPixelSize ("Dither Pixel Size (no grid)", Range(1, 8)) = 2
        _CellsPerSquare ("Dither Cells per Grid Square", Range(1, 16)) = 8
        [Toggle] _RideWarp ("Ride the Grid's Warp", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Opacity;
                half _TailOpacity;
                half _DitherPixelSize;
                half _CellsPerSquare;
                half _RideWarp;
            CBUFFER_END

            // Globals set by GridRenderSystem: each grid point's displacement (world units, one
            // texel per point), the grid's scrolled origin and spacing (w = 1 while a grid exists),
            // and its size in points.
            TEXTURE2D(_GridWarpTex);
            SAMPLER(sampler_GridWarpTex);
            float4 _GridWarpParams;
            float4 _GridWarpSize;

            static const half Bayer[16] =
            {
                0.0 / 16, 8.0 / 16, 2.0 / 16, 10.0 / 16,
                12.0 / 16, 4.0 / 16, 14.0 / 16, 6.0 / 16,
                3.0 / 16, 11.0 / 16, 1.0 / 16, 9.0 / 16,
                15.0 / 16, 7.0 / 16, 13.0 / 16, 5.0 / 16,
            };

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;

                // Mesh space: the corner's rest position in grid units (column, row).
                float2 meshCell : TEXCOORD1;
            };

            // A world position in grid units (column, row), scroll included.
            float2 ToGrid(float2 world)
            {
                return (world - _GridWarpParams.xy) / _GridWarpParams.z;
            }

            // The grid's displacement at a world position, bilinear between the four points around it.
            float2 WarpAt(float2 world)
            {
                float2 uv = (ToGrid(world) + 0.5) / _GridWarpSize.xy;
                return SAMPLE_TEXTURE2D_LOD(_GridWarpTex, sampler_GridWarpTex, uv, 0).rg;
            }

            // The rest position whose displaced point is this point: rest + warp(rest) = world,
            // solved by fixed-point iteration (exact while the warp stretches less than it moves).
            float2 Unwarp(float2 world)
            {
                float2 rest = world;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    rest = world - WarpAt(rest);
                }

                return rest;
            }

            Varyings Vertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.meshCell = 0;
                if (_GridWarpParams.w > 0.5)
                {
                    // Riding: this corner rests where it is and is drawn displaced. Otherwise it's
                    // drawn where it is, and its rest point is found by inverting the warp.
                    float2 rest = positionWS.xy;
                    if (_RideWarp > 0.5)
                    {
                        positionWS.xy += WarpAt(positionWS.xy);
                    }
                    else
                    {
                        rest = Unwarp(positionWS.xy);
                    }

                    output.meshCell = ToGrid(rest);
                }

                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            // The Bayer threshold for this pixel: from its cell in the warped grid's space when
            // there is a grid, so the pattern bends with the ripples; otherwise screen-space cells.
            half Threshold(Varyings input)
            {
                int2 cell;
                if (_GridWarpParams.w > 0.5)
                {
                    cell = (int2)floor(input.meshCell * _CellsPerSquare);
                }
                else
                {
                    cell = (int2)(input.positionCS.xy / _DitherPixelSize);
                }

                // & 3 keeps negative cells in 0..3 (two's complement), unlike % 4.
                cell &= 3;
                return Bayer[cell.y * 4 + cell.x];
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half coverage = texel.a * _Opacity * lerp(_TailOpacity, 1.0, saturate(input.uv.x));
                clip(coverage - Threshold(input) - 1e-3);

                // Kept pixels are drawn at full strength: the dither, not the blend, is the transparency.
                return half4(texel.rgb * _BaseColor.rgb, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
