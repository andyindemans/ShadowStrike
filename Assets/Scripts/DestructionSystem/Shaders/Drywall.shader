// Drywall sheet on a unit Cube scaled to (width, height, thickness), and the chunks broken off it.
// The damage mask (set per panel by DrywallPanel) is addressed by object-space xy, so the stock Cube mesh works:
// R = bullet holes, G / B = spall craters on the front (-z) / back (+z) face, A = broken cells.
// Holes are clipped with a noisy edge; craters show torn paper and exposed gypsum, shaded from the mask gradient.
// All of that is in the _DAMAGED variant only, which a panel switches to on its first hit. Untouched panels are plain
// opaque boxes without a mask and draw instanced. Detail noise is skipped once it is smaller than a pixel.
Shader "ShadowStrike/Drywall"
{
    Properties
    {
        _PaintColor ("Paint Colour", Color) = (0.87, 0.86, 0.83, 1)
        _PaintSmoothness ("Paint Smoothness", Range(0, 1)) = 0.22
        _PaintStipple ("Paint Stipple", Range(0, 1)) = 0.35
        _PaperColor ("Bare Paper Colour", Color) = (0.62, 0.59, 0.52, 1)
        _TornPaperColor ("Torn Paper Colour", Color) = (0.95, 0.94, 0.9, 1)
        _GypsumColor ("Gypsum Colour", Color) = (0.9, 0.89, 0.85, 1)
        _GypsumDarkening ("Crater Darkening", Range(0, 1)) = 0.45
        _CraterDepth ("Crater Depth (m)", Float) = 0.006
        _HoleRimDarkening ("Hole Rim Darkening", Range(0, 1)) = 0.7
        _EdgeNoise ("Edge Noise", Range(0, 1)) = 0.35
        _EdgeNoiseScale ("Edge Noise Scale (1/m)", Float) = 120
        _SideIsSurface ("Sides Use Surface", Range(0, 1)) = 0
        _Grain ("Wood Grain", Range(0, 1)) = 0
        [NoScaleOffset] _DamageMask ("Damage Mask", 2D) = "black" {}
        [HideInInspector] _PaintedFaces ("Painted Faces", Vector) = (1, 1, 0, 0)
    }

    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "DisableBatching" = "True" }

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.5
        #pragma multi_compile_local _ _DAMAGED

        sampler2D _DamageMask;
        float4 _DamageMask_TexelSize;
        fixed4 _PaintColor;
        fixed4 _PaperColor;
        fixed4 _TornPaperColor;
        fixed4 _GypsumColor;
        half _PaintSmoothness;
        half _PaintStipple;
        half _GypsumDarkening;
        half _HoleRimDarkening;
        half _EdgeNoise;
        half _SideIsSurface;
        half _Grain;
        float _CraterDepth;
        float _EdgeNoiseScale;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _PaintedFaces)
        UNITY_INSTANCING_BUFFER_END(Props)

        struct Input
        {
            float3 objPos;
            float3 objNormal;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.objPos = v.vertex.xyz;
            o.objNormal = v.normal;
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

        float3 ObjectScale()
        {
            return float3(length(unity_ObjectToWorld._m00_m10_m20),
                          length(unity_ObjectToWorld._m01_m11_m21),
                          length(unity_ObjectToWorld._m02_m12_m22));
        }

        float FaceSpall(float4 mask, float2 faces)
        {
            return dot(mask.gb, faces);
        }

        // 1 where noise with cells of the given size (m) is still visible, 0 where it is smaller than a pixel
        float Visible(float footprint, float cellSize)
        {
            return 1.0 - smoothstep(cellSize * 2.0, cellSize * 5.0, footprint);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 scale = ObjectScale();
            float3 p = IN.objPos * scale;
            float footprint = max(length(ddx(p)), length(ddy(p)));

            float front = step(IN.objNormal.z, -0.5);
            float back = step(0.5, IN.objNormal.z);
            float side = 1.0 - front - back;
            float2 faces = float2(front, back);
            float painted = dot(faces, UNITY_ACCESS_INSTANCED_PROP(Props, _PaintedFaces).xy);

            // below pixel size one random value per pixel looks the same, and still hides colour banding
            float stipple = 0.25 + 0.5 * Hash(floor(p * 900.0));
            float2 bumps = 0.0;
            float fine = Visible(footprint, 1.0 / 900.0);
            [branch] if (fine * _PaintStipple > 0.0)
            {
                stipple = lerp(stipple, ValueNoise(p * 900.0), fine);
                bumps = (float2(ValueNoise(p * 900.0 + 31.7), ValueNoise(p * 900.0 + 63.1)) - 0.5) * fine;
            }

            float woodGrain = 0.0;
            float streaks = Visible(footprint, 1.0 / 70.0) * _Grain;
            [branch] if (streaks > 0.0)
            {
                float3 along = scale.x > scale.y ? p.yxz : p;
                woodGrain = (ValueNoise(float3(along.x * 70.0, along.y * 2.5, along.z * 70.0)) - 0.5) * streaks;
            }

            fixed3 surface = lerp(_PaperColor.rgb, _PaintColor.rgb, painted);
            surface *= 1.0 + (stipple - 0.5) * 0.08 * _PaintStipple;
            surface *= 1.0 + woodGrain * 0.5;
            half smoothness = lerp(0.08, _PaintSmoothness, painted);

            float exposed = side * (1.0 - _SideIsSurface);
            float spall = 0.0;
            float torn = 0.0;
            float rim = 0.0;
            float n1 = 0.5;
            float n2 = 0.5;
            float2 slope = 0.0;

        #ifdef _DAMAGED
            float2 uv = IN.objPos.xy + 0.5;
            float2 texel = _DamageMask_TexelSize.xy;
            float4 mask = tex2D(_DamageMask, uv);
            float sx0 = FaceSpall(tex2D(_DamageMask, uv - float2(texel.x, 0)), faces);
            float sx1 = FaceSpall(tex2D(_DamageMask, uv + float2(texel.x, 0)), faces);
            float sy0 = FaceSpall(tex2D(_DamageMask, uv - float2(0, texel.y)), faces);
            float sy1 = FaceSpall(tex2D(_DamageMask, uv + float2(0, texel.y)), faces);

            [branch] if (max(mask.r, mask.a) + mask.g + mask.b > 0.0)
            {
                n1 = ValueNoise(p * _EdgeNoiseScale);
                n2 = ValueNoise(p * (_EdgeNoiseScale * 2.7) + 17.3);
            }
            float edge = (n1 * 0.65 + n2 * 0.35) - 0.5;

            float hole = max(mask.r, mask.a) + edge * _EdgeNoise;
            clip(0.5 - hole);
            rim = smoothstep(0.32, 0.5, hole);

            spall = FaceSpall(mask, faces);
            float spallEdge = spall + edge * 0.45;
            torn = smoothstep(0.34, 0.4, spallEdge) * (1.0 - smoothstep(0.47, 0.53, spallEdge));
            exposed = max(smoothstep(0.47, 0.53, spallEdge), exposed);

            // crater slope from the mask gradient, per metre in the object's axes
            slope = float2(sx1 - sx0, sy1 - sy0) / max(2.0 * texel * scale.xy, 1e-5);
        #endif

            float grain = 0.5;
            float crumbs = Visible(footprint, 1.0 / 420.0);
            [branch] if (crumbs * exposed > 0.0) grain = lerp(0.5, ValueNoise(p * 420.0 + 5.1), crumbs);

            fixed3 gypsum = _GypsumColor.rgb * (0.92 + grain * 0.12) * (1.0 + woodGrain * 0.3);
            gypsum *= lerp(1.0, 1.0 - _GypsumDarkening, saturate((spall - 0.5) * 2.0));

            fixed3 albedo = lerp(surface, _TornPaperColor.rgb, torn * (0.6 + 0.4 * n2));
            albedo = lerp(albedo, gypsum, exposed);
            smoothness = lerp(smoothness, 0.04, max(torn, exposed));
            albedo *= 1.0 - rim * _HoleRimDarkening;

            float2 tilt = slope * _CraterDepth
                        + bumps * (0.08 * _PaintStipple * painted * (1.0 - exposed))
                        + (float2(grain, n1) - 0.5) * (0.35 * exposed);

            float3 axis = normalize(IN.objNormal);
            float3 objectNormal = normalize(axis + float3(tilt * (1.0 - side), 0));
            float3 worldNormal = normalize(mul((float3x3)unity_ObjectToWorld, objectNormal / scale));

            float3 t = WorldNormalVector(IN, float3(1, 0, 0));
            float3 b = WorldNormalVector(IN, float3(0, 1, 0));
            float3 n = WorldNormalVector(IN, float3(0, 0, 1));
            o.Normal = normalize(float3(dot(worldNormal, t), dot(worldNormal, b), dot(worldNormal, n)));

            o.Albedo = albedo;
            o.Metallic = 0;
            o.Smoothness = smoothness;
            o.Occlusion = 1.0 - rim * 0.5;
            o.Alpha = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
