// Still lake surface. Shows the image PlanarReflection renders from a mirrored camera
// (global _PlanarReflectionTex), sampled in screen space and nudged by a few slow sine
// ripples, on top of a deep water color.
Shader "AnimatedBackground/PlanarReflectionWater"
{
    Properties
    {
        _BaseColor ("Deep Color", Color) = (0.02, 0.04, 0.09, 1)
        _ReflectionTint ("Reflection Tint", Color) = (0.75, 0.85, 1, 1)
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.6
        _RippleStrength ("Ripple Strength", Range(0, 0.03)) = 0.004
        _RippleScale ("Ripple Scale", Float) = 0.15
        _RippleSpeed ("Ripple Speed", Float) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Global, set by PlanarReflection: not a material property, so no material overrides it.
            TEXTURE2D(_PlanarReflectionTex);
            SAMPLER(sampler_PlanarReflectionTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ReflectionTint;
                half _ReflectionStrength;
                half _RippleStrength;
                float _RippleScale;
                float _RippleSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                Varyings output;
                output.positionCS = positions.positionCS;
                output.screenPos = ComputeScreenPos(positions.positionCS);
                output.positionWS = positions.positionWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.screenPos.xy / input.screenPos.w;

                float t = _Time.y * _RippleSpeed;
                float2 p = input.positionWS.xz * _RippleScale;
                float ripple = sin(p.x * 1.7 + t) * 0.5
                             + sin(p.y * 3.1 - t * 1.3) * 0.35
                             + sin((p.x + p.y) * 5.3 + t * 2.1) * 0.15;

                // The mirrored camera sees the world upside down: flip v to line it up.
                float2 reflectionUV = float2(uv.x, 1.0 - uv.y) + float2(0.0, ripple * _RippleStrength);
                half3 reflection = SAMPLE_TEXTURE2D(_PlanarReflectionTex, sampler_PlanarReflectionTex, reflectionUV).rgb;

                half3 color = _BaseColor.rgb + reflection * _ReflectionTint.rgb * _ReflectionStrength;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
