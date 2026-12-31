// Flame cards of a muzzle flash. The atlas holds heat only (white = hottest): four variants side by side, stars on
// top and side flames below. The mesh UVs cover the first column; MuzzleFlash picks the variant and ages the flame.
// Premultiplied, so the flame keeps its colour in front of bright walls and sky.
Shader "ShadowStrike/MuzzleFlash"
{
    Properties
    {
        [NoScaleOffset] _HeatTex ("Heat Atlas", 2D) = "black" {}
        [HDR] _CoreColor ("Core Colour", Color) = (3, 2.4, 1.5, 1)
        [HDR] _FlameColor ("Flame Colour", Color) = (2.2, 0.95, 0.25, 1)
        [HDR] _EdgeColor ("Edge Colour", Color) = (1, 0.2, 0.03, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.6
        _Erosion ("Erosion Over Life", Range(0, 1)) = 0.55
        [HideInInspector] _Variant ("Variant", Float) = 0
        [HideInInspector] _Age ("Age", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Blend One OneMinusSrcAlpha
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

            static const float VariantWidth = 0.25;

            sampler2D _HeatTex;
            half4 _CoreColor;
            half4 _FlameColor;
            half4 _EdgeColor;
            half _Opacity;
            half _Erosion;
            float _Variant;
            half _Age;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 toEye : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv + float2(_Variant * VariantWidth, 0);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.toEye = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half facing = smoothstep(0.03, 0.4, abs(dot(normalize(i.normal), normalize(i.toEye))));
                half eroded = 0.01 + _Age * _Erosion;
                half heat = saturate((tex2D(_HeatTex, i.uv).r - eroded) / (1 - eroded)) * facing;

                half3 colour = lerp(_EdgeColor.rgb, _FlameColor.rgb, smoothstep(0.0, 0.45, heat));
                colour = lerp(colour, _CoreColor.rgb, smoothstep(0.45, 0.95, heat));

                half4 col = half4(colour * heat, saturate(heat * 2) * _Opacity);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, fixed4(0, 0, 0, 0));
                return col;
            }
            ENDCG
        }
    }
}
