// Gypsum dust and grit particles from DrywallFX. A soft, lumpy puff drawn procedurally (no texture),
// tinted by the particle colour and dimmed by the scene's ambient and main light so it does not glow in the dark.
Shader "ShadowStrike/DrywallDust"
{
    Properties
    {
        _Softness ("Softness", Range(0.05, 1)) = 0.6
        _Lumpiness ("Lumpiness", Range(0, 1)) = 0.5
        _LightInfluence ("Light Influence", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            half _Softness;
            half _Lumpiness;
            half _LightInfluence;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                half3 lit = ShadeSH9(half4(0, 1, 0, 1)) + _LightColor0.rgb * 0.6;
                o.light = lerp(half3(1, 1, 1), lit, _LightInfluence);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                float lumps = ValueNoise(i.uv * 4.0) * 0.6 + ValueNoise(i.uv * 9.0 + 3.1) * 0.4;
                float edge = length(c) + (lumps - 0.5) * _Lumpiness;
                float alpha = (1.0 - smoothstep(1.0 - _Softness, 1.0, edge)) * (0.55 + 0.45 * lumps);

                fixed4 col = fixed4(i.color.rgb * i.light, i.color.a * alpha);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}
