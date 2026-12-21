// Background grid lines: web colour in RGB, remaining grid brightness in alpha, plus
// the colour of whatever is drawn near each point (GlowCapture's texture; a blurrier mip is a
// wider glow). Added on top of what's behind, so it all glows through Bloom. WebGL 2 safe.
Shader "BachAta/GridLines"
{
    Properties
    {
        [HDR] _Tint ("Tint", Color) = (0.12, 0.18, 0.6, 1)
        _GlowStrength ("Glow Strength", Float) = 0.6
        _GlowMip ("Glow Radius (mip level)", Range(0, 6)) = 2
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _GlowStrength;
                half _GlowMip;
            CBUFFER_END

            // Globals set by GlowCapture: the captured sprites and the world rect they cover (min xy, size).
            TEXTURE2D(_GlowCaptureTex);
            SAMPLER(sampler_GlowCaptureTex);
            float4 _GlowCaptureRect;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(positionWS);

                float2 uv = (positionWS.xy - _GlowCaptureRect.xy) / max(_GlowCaptureRect.zw, 1e-4);
                half3 glow = SAMPLE_TEXTURE2D_LOD(_GlowCaptureTex, sampler_GlowCaptureTex, uv, _GlowMip).rgb;
                half3 gridColor = input.color.rgb + input.color.a * _Tint.rgb;
                output.color = half4(gridColor + glow * _GlowStrength, _Tint.a);
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return input.color;
            }
            ENDHLSL
        }
    }
}
