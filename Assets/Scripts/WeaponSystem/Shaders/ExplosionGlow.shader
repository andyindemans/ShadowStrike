// Fireball and spark particles from ExplosionFX. An additive, lumpy glow drawn procedurally (no texture);
// colour and fade come from the particle colour.
Shader "ShadowStrike/ExplosionGlow"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 2
        _Softness ("Softness", Range(0.05, 1)) = 0.7
        _Lumpiness ("Lumpiness", Range(0, 1)) = 0.4
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"

            half _Intensity;
            half _Softness;
            half _Lumpiness;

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
                UNITY_FOG_COORDS(1)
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
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 c = i.uv * 2.0 - 1.0;
                float lumps = ValueNoise(i.uv * 4.0) * 0.6 + ValueNoise(i.uv * 9.0 + 7.3) * 0.4;
                float edge = length(c) + (lumps - 0.5) * _Lumpiness;
                float glow = (1.0 - smoothstep(1.0 - _Softness, 1.0, edge)) * (0.6 + 0.4 * lumps);

                fixed4 col = fixed4(i.color.rgb * (i.color.a * glow * _Intensity), 0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, fixed4(0, 0, 0, 0));
                return col;
            }
            ENDCG
        }
    }
}
