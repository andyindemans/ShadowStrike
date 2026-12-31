// Tracer rounds from TracerFX. Each round is a streak from the muzzle to its head and a disc on the head, both turned to
// the camera here. The streak is bright behind the head and leaves a faint line that fades, first at the muzzle. Widths
// stay within a share of the view height, so a round flying straight away from the eye still shows as a dot.
// Premultiplied, so tracers keep their colour in front of bright walls and sky.
Shader "ShadowStrike/Tracer"
{
    Properties
    {
        _Intensity ("Intensity", Float) = 4
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _TrailStrength ("Trail Strength", Range(0, 1)) = 0.3
        _HeadScale ("Head Width (x streak)", Range(1, 5)) = 2
        _MinWidth ("Min Width (share of view height)", Range(0, 0.02)) = 0.009
        _MaxWidth ("Max Width (share of view height)", Range(0, 0.1)) = 0.024
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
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

            static const float HeadLift = 0.1;      // m towards the eye, keeps the head out of the surface it hit

            half _Intensity;
            half _Opacity;
            half _TrailStrength;
            half _HeadScale;
            float _MinWidth;
            float _MaxWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 axis : NORMAL;           // muzzle to head
                float4 color : COLOR;
                float4 shape : TEXCOORD0;       // side (-1/1), head disc corner (-1/1, 0 on the streak), distance from the muzzle, distance flown
                float3 size : TEXCOORD1;        // width, streak length, trail length
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 color : COLOR;
                float3 cross : TEXCOORD0;       // offset from the axis, half width, height on the head disc
                float4 flight : TEXCOORD1;      // distance behind the head, streak length, trail length, share of the flight
                UNITY_FOG_COORDS(2)
            };

            v2f vert(appdata v)
            {
                bool onHead = v.shape.y != 0;
                float3 world = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                float3 toEye = normalize(_WorldSpaceCameraPos - world);
                float3 side = cross(v.axis, toEye);
                float sine = length(side);
                side = sine > 1e-5 ? side / sine : UNITY_MATRIX_V[0].xyz;
                float3 along = cross(toEye, side);

                float depth = max(-mul(UNITY_MATRIX_V, float4(world, 1)).z, _ProjectionParams.y);
                float viewHeight = 2 * depth / abs(UNITY_MATRIX_P._m11);
                float halfWidth = clamp(v.size.x, viewHeight * _MinWidth, viewHeight * _MaxWidth) * 0.5 * (onHead ? _HeadScale : 1);
                world += (side * v.shape.x + along * v.shape.y) * halfWidth;
                world += toEye * (onHead ? min(halfWidth, HeadLift) : 0);

                v2f o;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1));
                o.color = v.color.rgb;
                o.cross = float3(v.shape.x * halfWidth, halfWidth, v.shape.y);
                o.flight = float4(v.shape.w - v.shape.z, v.size.yz, v.shape.z / v.shape.w);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float behind = max(i.flight.x, 0);
                half streak = exp(-2.5 * behind / i.flight.y);
                half trail = saturate(1 - behind / i.flight.z);
                trail *= trail * smoothstep(0, 0.3, i.flight.w) * _TrailStrength;
                half brightness = max(streak, trail);

                float2 off = float2(i.cross.x / i.cross.y, i.cross.z);
                float distance = dot(off, off);
                half glow = saturate(1 - distance);
                glow *= glow;
                half core = saturate(1 - distance * 5) * streak;

                half3 colour = lerp(i.color, pow(i.color, 0.25), core) * _Intensity;     // hotter shade of the same hue
                half4 col = half4(colour, _Opacity) * (glow * brightness);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, fixed4(0, 0, 0, 0));
                return col;
            }
            ENDCG
        }
    }
}
