// Background for the underwater scene: a gradient picked by the view direction's height,
// so the water is light towards the surface and dark towards the depths no matter where
// the camera looks. Drawn first, never writes depth and ignores fog: the scene's fog
// color is chosen to match the gradient at the horizon, so lit objects fade into it.
Shader "AnimatedBackground/UnderwaterBackdrop"
{
    Properties
    {
        _BaseMap ("Gradient (v = 0 bottom)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        // sin(elevation) mapped to the bottom (v = 0) and top (v = 1) of the gradient.
        _LowSin ("Bottom (sin elevation)", Float) = -0.4
        _HighSin ("Top (sin elevation)", Float) = 0.55
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Background"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Skybox"
        }

        ZWrite Off
        Cull Off

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _LowSin;
                float _HighSin;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.positionWS - _WorldSpaceCameraPos);
                float v = saturate((direction.y - _LowSin) / (_HighSin - _LowSin));
                return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(0.5, v)) * _BaseColor;
            }
            ENDHLSL
        }
    }
}
