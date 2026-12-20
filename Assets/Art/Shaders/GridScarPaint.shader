// Writes the death-scar map (GridScarSystem), a render texture in the grid's mesh space.
// Pass 0 paints outline lines (rgb = colour, a = strength: 1 for a kill, more for a longer-lived
// scar), replacing what's there, so a new death restarts the dissolve. Pass 1 fades the map: a Blit
// that lowers alpha by _Decay.
Shader "BachAta/GridScarPaint"
{
    Properties
    {
        _MainTex ("Map (set by Blit)", 2D) = "black" {}
        _Decay ("Fade per frame", Float) = 0.01
    }

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            Blend One Zero

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
            };

            // A TEXCOORD, not COLOR: colour varyings can be low precision and clamped to 1 on GLES,
            // which would cap a longer-lived scar's strength.
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                return output;
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                return input.color;
            }
            ENDCG
        }

        Pass
        {
            Blend Off

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Fragment
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Decay;

            float4 Fragment(v2f_img input) : SV_Target
            {
                float4 map = tex2D(_MainTex, input.uv);
                map.a = max(0, map.a - _Decay);
                return map;
            }
            ENDCG
        }
    }
}
