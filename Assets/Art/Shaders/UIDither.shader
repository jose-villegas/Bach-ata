// A UI graphic drawn with ordered-dither transparency instead of a blend: each pixel is either
// fully drawn or dropped, against a 4x4 Bayer pattern in screen space, so a half-faded dim reads as
// an even screen of dark and clear dots in keeping with the neon look. The vertex colour's alpha
// (the graphic's colour times its CanvasGroup) sets how many pixels survive, so fading the
// CanvasGroup grows and thins the pattern.
Shader "LunarDeploy/UIDither"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _DitherPixelSize ("Dither Pixel Size", Range(1, 8)) = 2

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One Zero
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 2.0
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 world : TEXCOORD1;
            };

            sampler2D _MainTex;
            fixed4 _Color;
            float4 _ClipRect;
            half _DitherPixelSize;

            static const half Bayer[16] =
            {
                0.5 / 16, 8.5 / 16, 2.5 / 16, 10.5 / 16,
                12.5 / 16, 4.5 / 16, 14.5 / 16, 6.5 / 16,
                3.5 / 16, 11.5 / 16, 1.5 / 16, 9.5 / 16,
                15.5 / 16, 7.5 / 16, 13.5 / 16, 5.5 / 16,
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.world = input.vertex;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.color = input.color * _Color;
                return output;
            }

            fixed4 Fragment(Varyings input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, input.uv) * input.color;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.world.xy, _ClipRect);
                #endif

                uint2 cell = (uint2)floor(input.position.xy / _DitherPixelSize) % 4;
                clip(color.a - Bayer[cell.y * 4 + cell.x]);
                return fixed4(color.rgb, 1);
            }
            ENDCG
        }
    }
}
