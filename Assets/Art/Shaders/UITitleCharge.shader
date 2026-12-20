Shader "BachAta/UITitleCharge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Title Sprite", 2D) = "white" {}
        [HDR] _Color ("Neon Tint", Color) = (1.55, 1.55, 1.55, 1)
        [HDR] _ArcColor ("Electricity", Color) = (0.32, 1.9, 3.5, 1)
        _Period ("Seconds Between Pulses", Range(2, 10)) = 4
        _Travel ("Travel Time", Range(0.5, 2)) = 1.3
        _DitherPixelSize ("Dither Pixel Size", Range(1, 8)) = 2
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "CanUseSpriteAtlas" = "False" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float2 pulse : TEXCOORD1;
            };

            sampler2D _MainTex;
            half4 _Color;
            half4 _ArcColor;
            float _Period;
            float _Travel;
            half _DitherPixelSize;

            Varyings Vertex(appdata_full input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord.xy;
                output.color = input.color * _Color;
                float cycle = frac(_Time.y / _Period) * _Period;
                output.pulse = float2(cycle / _Travel, floor(cycle * 14));
                return output;
            }

            // Same 4x4 ordered pattern as the menu dim, locked to the display.
            half Threshold(float2 pixel)
            {
                static const half bayer[16] =
                {
                    0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5
                };
                uint2 cell = (uint2)floor(pixel / _DitherPixelSize) % 4;
                return (bayer[cell.y * 4 + cell.x] + 0.5) / 16;
            }

            // Interpolate the endpoints of each short segment so the bolt stays connected.
            float Zigzag(float x, float tick)
            {
                float2 points = frac((floor(x) + float2(0, 1)) * 0.1031 + tick * 0.373);
                points *= points + 33.33;
                points = frac(points * (points + points));
                return lerp(points.x, points.y, frac(x)) - 0.5;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                half4 sprite = tex2D(_MainTex, uv);
                half threshold = Threshold(input.position.xy);
                float radius = abs(uv.x - 0.5) * 2;
                // The center powers up first as the CRT panel opens.
                half coverage = saturate(input.color.a * 2.4 - radius * 1.4);
                clip(coverage - threshold);

                // Charge crosses the type, then splits at the ship and runs out to both wingtips.
                float wings = step(0.525, uv.y);
                float along = lerp(uv.x + (0.3 - uv.y) * 0.05, radius, wings);
                float front = lerp(input.pulse.x * 1.65 - 0.2, (input.pulse.x - 0.42) * 2.6, wings);
                float behind = front - along;
                half band = smoothstep(-0.09, 0.025, behind) * (1 - smoothstep(0.025, 0.31, behind));
                half3 rgb = sprite.rgb * input.color.rgb;
                if (band > 0)
                {
                    float seed = input.pulse.y + wings * 17;
                    float offset = Zigzag(uv.x * 39, seed) * 0.15 + Zigzag(uv.x * 113, seed) * 0.063;
                    float axis = lerp(0.31, 0.73 + 0.09 * radius, wings);
                    float arcDistance = abs(uv.y - axis - offset);
                    half wire = 1 - smoothstep(0.002, 0.011, arcDistance);
                    half halo = saturate(1 - arcDistance * 13);
                    half dots = step(threshold, band * 0.78);
                    rgb *= 1 + band * (0.5 + dots);
                    half3 arc = _ArcColor.rgb * (wire + halo * halo * 0.47) + wire * 1.5;
                    // The filament can bridge empty space, so fade it before the sprite's edge.
                    arc *= 1 - smoothstep(0.88, 0.98, radius);
                    return half4(rgb * sprite.a + arc * band, sprite.a);
                }

                return half4(rgb * sprite.a, sprite.a);
            }
            ENDCG
        }
    }
}
