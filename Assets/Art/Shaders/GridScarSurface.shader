// The grid's surface, showing the death-scar map. The mesh is the grid's own warped points with
// UVs in its mesh space (column, row + wraps), so a scar is glued to its patch of grid and bends
// with every ripple after it was drawn. Pixels are kept or dropped against a Bayer pattern tiled in
// the same mesh space (_CellsPerSquare a side, like the sparks), with the map's strength as the
// coverage, so a scar dissolves cell by cell. Added on top, so it glows through Bloom. WebGL 2 safe.
Shader "BachAta/GridScarSurface"
{
    Properties
    {
        _Intensity ("Intensity", Range(0, 8)) = 1.5
        _CellsPerSquare ("Dither Cells per Grid Square", Range(1, 16)) = 8
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-99" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Intensity;
                half _CellsPerSquare;
            CBUFFER_END

            // Globals: the scar map (GridScarSystem) and the grid's size in points (GridRenderSystem).
            TEXTURE2D(_GridScarTex);
            SAMPLER(sampler_GridScarTex);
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 scar = SAMPLE_TEXTURE2D(_GridScarTex, sampler_GridScarTex, input.uv);

                // The dither cell in mesh space: the UV back in grid squares, times the cells per square.
                int2 cell = (int2)floor(input.uv * _GridWarpSize.xy * _CellsPerSquare);
                cell &= 3;
                clip(scar.a - Bayer[cell.y * 4 + cell.x] - 1e-3);
                return half4(scar.rgb * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
