Shader "BachAta/BossReveal"
{
    Properties
    {
        [MainTexture] _BaseMap ("Outline", 2D) = "white" {}
        [MainColor][HDR] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Reveal ("Opacity, dissolve, glitch, reveal Y", Vector) = (1, 0, 0, 0)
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
                half4 _BaseColor;
                float4 _Reveal;
            CBUFFER_END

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
                float2 world : TEXCOORD1;
                float2 slide : TEXCOORD2;
            };

            Varyings Vertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.world = world.xy;
                output.uv = input.uv;
                // The same scan line must shift horizontally across rotated and mirrored quads.
                output.slide = TransformWorldToObjectDir(float3(1, 0, 0), false).xy;
                return output;
            }

            float Noise(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                half4 tint = _BaseColor;
                tint.a *= _Reveal.x;
                if (_Reveal.y > 0)
                {
                    // Coarse islands break into smaller flecks along the rising, hot edge.
                    float grain = Noise(floor(input.world * 4)) * 0.28 + Noise(floor(input.world * 19)) * 0.18;
                    float height = saturate(0.5 + (input.world.y - _Reveal.w) / 8.0);
                    float cover = 1.12 * (1 - _Reveal.y) - height * 0.54 - grain;
                    clip(cover);
                    tint.rgb += (1 - smoothstep(0, 0.12, cover)) * half3(1.3, 0.55, 1.6);
                }
                else if (_Reveal.w > 0)
                {
                    // Keep the incoming walker below the score and objective.
                    tint.a *= smoothstep(0, 0.42, _Reveal.w - input.world.y);
                }
                if (_Reveal.z > 0)
                {
                    float stripe = floor(input.world.y * 9);
                    float offset = Noise(float2(stripe, floor(_Reveal.z * 16))) * 2 - 1;
                    float jitter = _Reveal.z * offset;
                    uv += input.slide * (jitter * 0.46);
                    clip(0.5 - max(abs(uv.x - 0.5), abs(uv.y - 0.5)));
                    tint.rgb = lerp(tint.rgb, offset > 0 ? half3(0.2, 1.7, 2.4) : half3(2.1, 0.25, 1.7), abs(jitter));
                }
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * tint;
            }
            ENDHLSL
        }
    }
}
