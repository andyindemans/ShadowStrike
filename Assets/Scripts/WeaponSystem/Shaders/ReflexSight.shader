// Window of a reflex (red dot) sight. Drawn on a Quad (local +z = line of sight, the eye on the -z side).
// The dot is collimated: it is drawn where the eye ray through the glass runs parallel to the line of
// sight, so it sits at infinity — it stays on target while the window sways and only shows through the glass.
Shader "ShadowStrike/ReflexSight"
{
    Properties
    {
        _GlassTint ("Glass Tint", Color) = (0.25, 0.45, 0.6, 0.12)
        _DotColor ("Dot Colour", Color) = (1, 0.08, 0.04, 1)
        _DotIntensity ("Dot Intensity", Float) = 1.5
        _DotRadius ("Dot Radius", Float) = 0.0035
        _GlowSize ("Glow Size", Float) = 0.004
        _GlowStrength ("Glow Strength", Range(0, 1)) = 0.35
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
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _GlassTint;
            float4 _DotColor;
            float _DotIntensity;
            float _DotRadius;
            float _GlowSize;
            float _GlowStrength;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 panePos : TEXCOORD0;   // pane-frame metres
                float3 eyePos : TEXCOORD1;    // pane-frame metres
            };

            v2f vert(appdata v)
            {
                float3 scale = float3(
                    length(unity_ObjectToWorld._m00_m10_m20),
                    length(unity_ObjectToWorld._m01_m11_m21),
                    length(unity_ObjectToWorld._m02_m12_m22));

                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.panePos = v.vertex.xyz * scale;
                o.eyePos = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz * scale;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 ray = i.panePos - i.eyePos;
                float fromBehind = step(0, ray.z);
                float offAxis = length(ray.xy / max(abs(ray.z), 1e-4));

                float aa = fwidth(offAxis);
                float core = 1 - smoothstep(_DotRadius - aa, _DotRadius + aa, offAxis);
                float glow = exp(-max(offAxis - _DotRadius, 0) / max(_GlowSize, 1e-5)) * _GlowStrength;
                float dotMask = saturate(core + glow) * fromBehind;

                float3 colour = _GlassTint.rgb * _GlassTint.a + _DotColor.rgb * _DotIntensity * dotMask;
                return float4(colour, saturate(_GlassTint.a + dotMask));
            }
            ENDCG
        }
    }
}
