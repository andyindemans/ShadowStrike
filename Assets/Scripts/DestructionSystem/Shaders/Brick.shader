// Brick walls and the pieces that break off them (meshes from BrickMeshBuilder); also the concrete of lintels and sills.
// Vertex colour: r soot, g cracks, b tint of the brick, a surface (0 = face, 0.5 = broken joint, 1 = broken through).
// Mask map: r centre line of the joints, g occlusion, b brick (1) or mortar (0), a smoothness.
Shader "ShadowStrike/Brick"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Face Albedo", 2D) = "white" {}
        [NoScaleOffset] [Normal] _BumpMap ("Face Normal", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap ("Face Mask", 2D) = "white" {}
        _BumpScale ("Face Normal Strength", Range(0, 2)) = 1
        [NoScaleOffset] _CoreTex ("Broken Albedo", 2D) = "white" {}
        [NoScaleOffset] [Normal] _CoreBump ("Broken Normal", 2D) = "bump" {}
        _CoreColor ("Broken Colour", Color) = (1, 1, 1, 1)
        _MortarColor ("Mortar Colour", Color) = (0.62, 0.59, 0.54, 1)
        _JointMortar ("Mortar Left On Broken Joints", Range(0, 1)) = 0.7
        _TintDark ("Dark Brick Tint", Color) = (0.6, 0.55, 0.56, 1)
        _TintLight ("Light Brick Tint", Color) = (1, 0.9, 0.82, 1)
        _TintBoost ("Light Brick Boost", Range(1, 2)) = 1.3
        _SootColor ("Soot Colour", Color) = (0.035, 0.032, 0.03, 1)
        _SootStrength ("Soot Strength", Range(0, 1)) = 0.85
        [HideInInspector] _Soot ("Piece Soot", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" "DisableBatching" = "True" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.5

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _MaskMap;
        sampler2D _CoreTex;
        sampler2D _CoreBump;
        half _BumpScale;
        fixed4 _CoreColor;
        fixed4 _MortarColor;
        half _JointMortar;
        fixed4 _TintDark;
        fixed4 _TintLight;
        half _TintBoost;
        fixed4 _SootColor;
        half _SootStrength;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(half, _Soot)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
            float3 objPos;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.objPos = v.vertex.xyz;
        }

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float ValueNoise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                             lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                             lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            float3 p = IN.objPos;
            float broken = step(0.25, IN.color.a);

            fixed3 albedo = tex2D(_MainTex, uv).rgb;
            half3 normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
            fixed4 mask = tex2D(_MaskMap, uv);

            half t = IN.color.b;
            fixed3 tint = lerp(_TintDark.rgb, fixed3(1, 1, 1), smoothstep(0.0, 0.4, t));
            tint = lerp(tint, _TintLight.rgb * _TintBoost, smoothstep(0.65, 1.0, t));
            albedo *= lerp(fixed3(1, 1, 1), tint, mask.b);

            float crack = IN.color.g * (1.0 - broken);
            float soot = max(IN.color.r, UNITY_ACCESS_INSTANCED_PROP(Props, _Soot) * 0.8);
            float jointCrack = 0.0;

            // only broken, cracked or burnt bricks pay for the noise; derivatives are undefined inside a branch
            float2 dx = ddx(uv);
            float2 dy = ddy(uv);
            [branch] if (broken + crack + soot > 0.0)
            {
                float coarse = ValueNoise(p * 38.0);
                float fine = ValueNoise(p * 150.0 + 7.7);

                [branch] if (broken > 0.0)
                {
                    fixed3 core = tex2Dgrad(_CoreTex, uv, dx, dy).rgb * _CoreColor.rgb;
                    float mortarShare = lerp(_JointMortar, 0.06, saturate(IN.color.a * 2.0 - 1.0));
                    float mortar = smoothstep(-0.08, 0.08, mortarShare - (coarse * 0.65 + fine * 0.35));
                    albedo = lerp(core * lerp(fixed3(1, 1, 1), tint, 0.6), _MortarColor.rgb * (0.78 + 0.3 * fine), mortar);
                    normal = UnpackNormal(tex2Dgrad(_CoreBump, uv, dx, dy));
                }

                [branch] if (crack > 0.0)
                {
                    jointCrack = smoothstep(0.62, 0.9, mask.r + (fine - 0.5) * 0.3) * step(ValueNoise(p * 11.0 + 3.1), saturate(crack * 1.5 - 0.15));
                    float slant = p.x * 5.0 + p.y * 2.6 * sign(ValueNoise(p * 2.0 + 5.0) - 0.5) + ValueNoise(p * 9.0 + 21.0) * 0.55 + (fine - 0.5) * 0.03;
                    float hairline = (1.0 - smoothstep(0.004, 0.014, abs(frac(slant) - 0.5))) * step(ValueNoise(p * 7.0 + 11.0), saturate(crack * 1.2 - 0.5)) * mask.b;
                    albedo *= 1.0 - 0.8 * max(jointCrack, hairline);
                }

                [branch] if (soot > 0.0)
                {
                    float cloud = ValueNoise(p * 5.0 + 1.9) * 0.6 + coarse * 0.4;
                    soot = smoothstep(0.12, 0.95, soot + (cloud - 0.5) * 0.45 * saturate(soot * 4.0)) * _SootStrength;
                    albedo = lerp(albedo, _SootColor.rgb * (0.7 + 0.6 * fine), soot);
                }
            }

            o.Normal = normal;
            o.Albedo = albedo;
            o.Metallic = 0;
            o.Smoothness = lerp(mask.a, 0.05, max(broken, soot));
            o.Occlusion = lerp(mask.g, 0.85, broken) * (1.0 - 0.6 * jointCrack);
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
