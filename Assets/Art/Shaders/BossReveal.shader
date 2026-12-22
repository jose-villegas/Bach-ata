Shader "BachAta/BossReveal"
{
    Properties
    {
        [MainTexture] _BaseMap ("Outline", 2D) = "white" {}
        [MainColor][HDR] _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Reveal ("Opacity, dissolve, glitch, reveal Y", Vector) = (1, 0, 0, 0)
        _Shadow ("Shadow: world offset XY, opacity, mip bias", Vector) = (0, 0, 0, 0)
        [HDR] _Glint ("Plate reflection", Color) = (1, 1, 1, 1)
        _Halo ("Rim glow", Range(0, 1)) = 0
        _HaloMip ("Glow mip bias", Range(0, 5)) = 3
        [HideInInspector] _Bevel ("Plate bevel", Float) = 0
        [HideInInspector] _SrcBlend ("Source blend", Float) = 5
        [HideInInspector] _DstBlend ("Destination blend", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend [_SrcBlend] [_DstBlend]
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
                half4 _Glint;
                half _Halo;
                half _HaloMip;
                half _Bevel;
                half _SrcBlend;
                float4 _Reveal;
                float4 _Shadow;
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
                float2 shadowOffset : TEXCOORD3;
                half2 light : TEXCOORD4;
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
                // World-down stays down as mirrored plates turn. Shrink the offset on tiny fragments.
                float2 offset = TransformWorldToObjectDir(float3(_Shadow.xy, 0), false).xy;
                output.shadowOffset = offset / max(1.0, 12.0 * max(abs(offset.x), abs(offset.y)));
                output.light = TransformWorldToObjectDir(float3(-0.45, 0.89, 0)).xy;
                return output;
            }

            float Noise(float2 cell)
            {
                float3 p = frac(cell.xyx * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            half3 Plate(half3 surface, half2 light, half3 tint)
            {
                half facing = dot(surface.rg * 2.0h - 1.0h, light);
                half across = surface.b * 4.0h - 2.0h;
                // A fixed light slides across the bevel as a plate turns. Leave the far lip cobalt.
                half crest = 1.0h - smoothstep(0.08h, 0.74h, abs(across - facing * 0.72h));
                half shine = crest * (0.18h + 0.87h * facing * facing);
                half blue = 1.12h - 0.58h * smoothstep(0.2h, 1.55h, abs(across));
                return blue * tint + shine * _Glint.rgb;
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
                half4 mask = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half4 stroke = mask * tint;
                // Additive warnings and flashes use straight alpha. Only outlines are premultiplied.
                if (_SrcBlend != 1)
                {
                    return stroke;
                }
                if (_Bevel > 0)
                {
                    stroke.rgb = Plate(mask.rgb, input.light, tint.rgb);
                }
                stroke.rgb *= stroke.a;
                float2 edge = min(uv, 1.0 - uv);
                half margin = smoothstep(0.0, 0.055, min(edge.x, edge.y));
                if (_Halo > 0)
                {
                    half glow = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv, _HaloMip).a;
                    half falloff = smoothstep(0.0, 0.13, min(edge.x, edge.y));
                    stroke.rgb += tint.rgb * tint.a * glow * _Halo * (1.0h - mask.a) * falloff;
                }
                if (_Shadow.z > 0)
                {
                    // A softer copy of the same rim sits behind the ink in this draw call.
                    half shade = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, uv - input.shadowOffset, _Shadow.w).a;
                    stroke.a += (1.0h - stroke.a) * shade * saturate(_Shadow.z) * tint.a * margin;
                }
                return stroke;
            }
            ENDHLSL
        }
    }
}
