// Aurora band, drawn on the ribbon mesh that AuroraCurtain rebuilds every frame.
// uv.x is arc length along the band in km, uv.y runs from the lower edge (0) to the top (1).
// Vertex colour carries the per-column tint and brightness from the script.
//
// Modelled on photos: a soft glowing veil, not a comb. The lower edge is the brightest part
// (green, slightly yellow), the light fades slowly upwards and turns violet/magenta in the
// faint top. Thin streaks run up the veil but stay subtle, and the brightness drifts in
// broad patches along the band.
// Additive, no depth write, both faces: where the band folds the layers add up.
Shader "AnimatedBackground/AuroraRibbon"
{
    Properties
    {
        [HDR] _EdgeColor ("Lower edge colour", Color) = (0.55, 2.2, 0.75, 1)
        [HDR] _LowColor ("Low colour", Color) = (0.12, 1.3, 0.55, 1)
        [HDR] _HighColor ("High colour", Color) = (0.9, 0.2, 1.0, 1)
        _Intensity ("Intensity", Float) = 1
        _HighGlow ("Violet top strength", Float) = 0.45
        _RayDensity ("Streaks per km", Float) = 90
        _RaySpeed ("Streak drift speed", Float) = 0.25
        _RayContrast ("Streak contrast", Range(0, 1)) = 0.45
        _RaySlant ("Streak slant", Float) = 0.6
        _EdgeSoftness ("Lower edge softness", Range(0.005, 0.3)) = 0.035
        _Falloff ("Upward falloff", Float) = 3.2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _EdgeColor;
                half4 _LowColor;
                half4 _HighColor;
                float _Intensity;
                float _HighGlow;
                float _RayDensity;
                float _RaySpeed;
                float _RayContrast;
                float _RaySlant;
                float _EdgeSoftness;
                float _Falloff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            float Hash(float n)
            {
                return frac(sin(n) * 43758.5453);
            }

            // Smooth 1D value noise in [0, 1].
            float Noise(float x)
            {
                float i = floor(x);
                float f = frac(x);
                return lerp(Hash(i), Hash(i + 1.0), f * f * (3.0 - 2.0 * f));
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float u = input.uv.x;
                float v = saturate(input.uv.y);
                float t = _Time.y * _RaySpeed;

                // Streaks: three octaves of noise along the band, slightly slanted with height,
                // each drifting at its own speed. Kept soft: they modulate the veil, not cut it.
                float x = u * _RayDensity + v * _RaySlant;
                float streak = Noise(x * 0.5 + t * 0.6) * 0.5
                             + Noise(x * 1.3 - t + 17.0) * 0.33
                             + Noise(x * 3.1 + t * 1.7 + 41.0) * 0.17;
                // Fade the streaks out where they get thinner than a few pixels (far away), or they shimmer.
                float pixelsPerStreak = 1.0 / max(fwidth(x), 1e-4);
                float contrast = _RayContrast * saturate((pixelsPerStreak - 3.0) / 6.0);
                float rays = lerp(1.0, smoothstep(0.15, 0.85, streak) * 1.7, contrast);

                // Broad brighter and dimmer patches drifting along the band.
                float patches = 0.25 + 1.0 * Noise(u * 2.0 + _Time.y * 0.01 + 3.0) * (0.6 + 0.4 * Noise(u * 9.0 + 71.0));

                // The top undulates slowly instead of ending in a straight line.
                float reach = lerp(0.65, 1.0, Noise(u * 3.0 + 113.0 + _Time.y * 0.006));
                float top = 1.0 - smoothstep(reach * 0.35, reach, v);

                // Bright, fairly crisp lower edge; long soft fade above it.
                float lower = smoothstep(0.0, _EdgeSoftness, v);
                float edge = exp(-v * 40.0);
                float body = exp(-v * _Falloff);

                half3 green = lerp(_EdgeColor.rgb, _LowColor.rgb, smoothstep(0.0, 0.25, v));
                half3 veil = green * (body + edge * 0.6);
                // Violet top: its own soft hump so it survives the falloff of the green.
                float upper = smoothstep(0.2, 0.55, v) * (1.0 - smoothstep(0.6, 1.0, v));
                veil += _HighColor.rgb * upper * _HighGlow;

                half3 color = veil * lower * top * rays * patches * _Intensity;
                return half4(color * input.color.rgb, 1.0);
            }
            ENDHLSL
        }
    }
}
