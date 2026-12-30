// Ocular glass of a magnified scope. Drawn on a Quad (local +z = line of sight, the eye on the -z side).
// Each eye ray through the glass samples the ScopeOptic camera's view at 1/magnification of its angle,
// so the picture stays true to the eye position: it shifts and shades with the exit pupil when the eye
// is off-axis or at the wrong distance. Per-renderer values come from ScopeOptic via a MaterialPropertyBlock.
Shader "ShadowStrike/ScopeLens"
{
    Properties
    {
        _GlassColor ("Glass Colour", Color) = (0.015, 0.02, 0.025, 1)
        _RimDarkening ("Rim Darkening Start", Range(0, 1)) = 0.9
        _EyeBoxRadius ("Eye Box Radius (m)", Float) = 0.01
        _EyeBoxSoftness ("Eye Box Softness (m)", Float) = 0.008
        _ReticleColor ("Reticle Colour", Color) = (0, 0, 0, 1)
        _ReticleFineWidth ("Reticle Fine Width", Float) = 0.0012
        _ReticlePostWidth ("Reticle Post Width", Float) = 0.004
        _ReticlePostStart ("Reticle Post Start", Float) = 0.06
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "DisableBatching" = "True" }
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _ScopeTex;
            float _ScopeActive;
            float _TanHalfFov;
            float _Magnification;
            float _ExitPupilDistance;

            float4 _GlassColor;
            float _RimDarkening;
            float _EyeBoxRadius;
            float _EyeBoxSoftness;
            float4 _ReticleColor;
            float _ReticleFineWidth;
            float _ReticlePostWidth;
            float _ReticlePostStart;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 lensPos : TEXCOORD0;   // xyz: lens-frame metres, w: lens radius
                float3 eyePos : TEXCOORD1;    // lens-frame metres
            };

            v2f vert(appdata v)
            {
                float3 scale = float3(
                    length(unity_ObjectToWorld._m00_m10_m20),
                    length(unity_ObjectToWorld._m01_m11_m21),
                    length(unity_ObjectToWorld._m02_m12_m22));

                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.lensPos = float4(v.vertex.xyz * scale, 0.5 * scale.x);
                o.eyePos = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz * scale;
                return o;
            }

            float LineMask(float offsetFromLine, float width, float aa)
            {
                return 1 - smoothstep(width * 0.5 - aa, width * 0.5 + aa, offsetFromLine);
            }

            float4 frag(v2f i) : SV_Target
            {
                float radius = i.lensPos.w;
                float edge = length(i.lensPos.xy) / radius;
                clip(1 - edge);

                float3 ray = i.lensPos.xyz - i.eyePos;
                float2 eyeTan = ray.xy / max(ray.z, 1e-4);

                float2 uv = 0.5 + 0.5 * eyeTan / max(_Magnification * _TanHalfFov, 1e-6);
                float2 inView = step(0, uv) * step(uv, 1);
                float3 view = tex2D(_ScopeTex, uv).rgb * inView.x * inView.y;

                float pupilT = _ExitPupilDistance / max(-i.eyePos.z, 1e-4);
                float2 pupilHit = lerp(i.lensPos.xy, i.eyePos.xy, pupilT);
                float eyeBox = 1 - smoothstep(_EyeBoxRadius - _EyeBoxSoftness, _EyeBoxRadius + _EyeBoxSoftness, length(pupilHit));
                float rim = 1 - smoothstep(_RimDarkening, 1, edge);

                float2 offAxis = abs(eyeTan);
                float2 aa = fwidth(eyeTan);
                float verticalWidth = offAxis.y < _ReticlePostStart ? _ReticleFineWidth : _ReticlePostWidth;
                float horizontalWidth = offAxis.x < _ReticlePostStart ? _ReticleFineWidth : _ReticlePostWidth;
                float reticle = max(LineMask(offAxis.x, verticalWidth, aa.x), LineMask(offAxis.y, horizontalWidth, aa.y)) * _ReticleColor.a;

                float3 scope = lerp(view * eyeBox * rim, _ReticleColor.rgb, reticle);
                return float4(lerp(_GlassColor.rgb, scope, _ScopeActive), 1);
            }
            ENDCG
        }
    }
}
