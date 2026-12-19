// A neon frame with capsules of light running around its line. The frame sprite is drawn as the UI's
// default shader draws it (an HDR tint the bloom turns to glow); a capsule adds light of the frame's
// tint around the line, brightest on it and fading either side, which the bloom spreads into a wider
// glow travelling round. The light is shaped from the line itself, not the sprite: the sprite's
// centre is stretched across the panel, and with it any faint tint it has. NeonRim (a mesh effect) gives
// every vertex its place: TEXCOORD1 its position from the rect's centre, TEXCOORD2 the half size of
// the line's path. From those a pixel finds how far round the frame it sits, so the capsules follow
// the line at the same speed and spacing on a small button as on a big panel, and meet themselves
// seamlessly at the end of a lap.
Shader "LunarDeploy/UINeonRim"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (5, 5, 5, 1)
        _CapsuleLength ("Capsule Length", Float) = 110
        _CapsuleSoftness ("Capsule Softness", Float) = 55
        _CapsuleSpacing ("Capsule Spacing", Float) = 420
        _CapsuleSpeed ("Capsule Speed", Float) = 120
        _CapsuleWidth ("Capsule Width", Float) = 9
        _CapsuleCorner ("Line Corner Radius", Float) = 6
        _CapsuleBoost ("Capsule Boost", Float) = 1.6

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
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
        Blend One OneMinusSrcAlpha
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
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 place : TEXCOORD1;
                float2 path : TEXCOORD2;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 world : TEXCOORD1;
                float4 rim : TEXCOORD2;
            };

            sampler2D _MainTex;
            half4 _Color;
            half4 _TextureSampleAdd;
            float4 _ClipRect;
            float _CapsuleLength;
            float _CapsuleSoftness;
            float _CapsuleSpacing;
            float _CapsuleSpeed;
            half _CapsuleBoost;
            float _CapsuleWidth;
            float _CapsuleCorner;
            int _UIVertexColorAlwaysGammaSpace;

            // How far round the line's path a point sits, clockwise from its top-left corner: the point goes
            // to its nearest side and slides onto it, so the four sides meet at the corners.
            float AroundThePath(float2 place, float2 path)
            {
                float2 along = clamp(place, -path, path);
                float2 room = path - abs(place);
                float top = along.x + path.x;
                float right = 2 * path.x + path.y - along.y;
                float bottom = 3 * path.x + 2 * path.y - along.x;
                float left = 4 * path.x + 3 * path.y + along.y;
                float leftRight = place.x > 0 ? right : left;
                float topBottom = place.y > 0 ? top : bottom;
                return room.y < room.x ? topBottom : leftRight;
            }

            // How far a point is from the line, a rounded rectangle through the path's corners.
            float FromTheLine(float2 place, float2 path)
            {
                float2 beyond = abs(place) - path + _CapsuleCorner;
                return abs(length(max(beyond, 0)) + min(max(beyond.x, beyond.y), 0) - _CapsuleCorner);
            }

            half Capsule(float2 place, float2 path)
            {
                float lap = 4 * (path.x + path.y);
                float count = max(1, round(lap / _CapsuleSpacing));
                float period = lap / count;
                float offset = (frac((AroundThePath(place, path) - _CapsuleSpeed * _Time.y) / period) - 0.5) * period;
                float halfLength = _CapsuleLength * 0.5;
                half along = 1 - smoothstep(halfLength - _CapsuleSoftness, halfLength + _CapsuleSoftness, abs(offset));
                half across = 1 - smoothstep(0, _CapsuleWidth, FromTheLine(place, path));
                return along * across * across;
            }

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.world = input.vertex;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                output.rim = float4(input.place, input.path);
                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                {
                    input.color.rgb = UIGammaToLinear(input.color.rgb);
                }

                output.color = input.color * _Color;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 sprite = tex2D(_MainTex, input.uv) + _TextureSampleAdd;
                half4 color = input.color * sprite;
                half visible = input.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                half clipping = UnityGet2DClipping(input.world.xy, _ClipRect);
                color.a *= clipping;
                visible *= clipping;
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                // Added light: it brightens what is behind the frame without covering it.
                half3 capsule = input.color.rgb * (Capsule(input.rim.xy, input.rim.zw) * _CapsuleBoost * visible);
                return half4(color.rgb * color.a + capsule, color.a);
            }
            ENDCG
        }
    }
}
