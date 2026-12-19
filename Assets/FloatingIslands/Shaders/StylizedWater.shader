// Painted river / pool surface. The Blender generator writes, per vertex:
//   uv0.x = metres across the stream (pool: arc length around the landing point)
//   uv0.y = metres along the flow (pool: distance from where the small fall lands)
//   color.r = foam (1 against the banks, at the lip, where a fall lands), color.g = flow speed
// The colour goes from a deeper aqua in open water to a light aqua near the banks, soft
// pale streaks slide downstream, and a white foam band with a broken, rounded edge hugs the
// banks and swirls where the fall lands. Opaque and unlit-ish (sun colour only tints it), so it
// reads as painted rather than reflective. Everything moves with _Time: no script needed.
Shader "FloatingIslands/StylizedWater"
{
    Properties
    {
        _DeepColor ("Open water", Color) = (0.24, 0.66, 0.78, 1)
        _ShallowColor ("Near the banks", Color) = (0.55, 0.87, 0.9, 1)
        _StreakColor ("Streaks", Color) = (0.78, 0.95, 0.97, 1)
        _FoamColor ("Foam", Color) = (0.96, 0.99, 1, 1)
        _FlowSpeed ("Flow speed (m/s)", Float) = 0.9
        _StreakScale ("Streak scale (1/m)", Float) = 1.1
        _StreakAmount ("Streak amount", Range(0, 1)) = 0.55
        _FoamCut ("Foam threshold", Range(0, 1)) = 0.55
        _FoamNoise ("Foam edge noise", Range(0, 1)) = 0.45
        _LightTint ("Sun tint", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor;
            half4 _ShallowColor;
            half4 _StreakColor;
            half4 _FoamColor;
            float _FlowSpeed;
            float _StreakScale;
            half _StreakAmount;
            half _FoamCut;
            half _FoamNoise;
            half _LightTint;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            float hash2(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise2(float2 x)
            {
                float2 i = floor(x);
                float2 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash2(i), hash2(i + float2(1, 0)), f.x),
                            lerp(hash2(i + float2(0, 1)), hash2(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float speed = input.color.g;
                half foamMask = input.color.r;
                // Flow coordinates: along the stream the pattern slides downstream.
                float2 p = float2(input.uv.x, input.uv.y - t * _FlowSpeed * speed) * _StreakScale;
                half n1 = noise2(p * float2(1.6, 0.45));
                half n2 = noise2(p * float2(3.1, 0.9) + float2(7.1, 3.3));
                half n3 = noise2(float2(input.uv.x, input.uv.y - t * _FlowSpeed * speed * 1.4) * 2.2 + 19.7);

                half shallow = saturate(foamMask * 1.6);
                half3 color = lerp(_DeepColor.rgb, _ShallowColor.rgb, shallow);
                half streak = smoothstep(0.58, 0.78, n1 * 0.6 + n2 * 0.4);
                color = lerp(color, _StreakColor.rgb, streak * _StreakAmount);

                // Foam: the mask pushed around by noise, cut into a band with a soft edge.
                half f = foamMask + (n3 - 0.5) * _FoamNoise + (n2 - 0.5) * _FoamNoise * 0.5;
                half foam = smoothstep(_FoamCut - 0.04, _FoamCut + 0.04, f);
                color = lerp(color, _FoamColor.rgb, foam);

                Light light = GetMainLight();
                color *= lerp(1.0, light.color, _LightTint);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
