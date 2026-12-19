// Illustrative interior props (the potted plants): a flat dark body that reads as a silhouette
// against the lit city, with a neon rim on the edges that face the light (the window glow or the
// "24H" sign). Flat-shaded meshes keep the faceted, drawn look of the rest of the scene.
Shader "NeonCity/RimSilhouette"
{
    Properties
    {
        _BaseColor ("Body", Color) = (0.06, 0.04, 0.1, 1)
        _ShadeColor ("Body Lit Side", Color) = (0.12, 0.07, 0.2, 1)
        [HDR] _RimColor ("Rim", Color) = (1, 0.37, 0.85, 1)
        _RimDirection ("Rim Light Direction (world)", Vector) = (0.5, 0.4, 1, 0)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.5
        _RimWrap ("Rim Wrap", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _ShadeColor;
            half4 _RimColor;
            float4 _RimDirection;
            half _RimPower;
            half _RimWrap;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings input, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(input.normalWS) * (front ? 1.0 : -1.0);
                float3 v = normalize(GetCameraPositionWS() - input.positionWS);
                float3 l = normalize(_RimDirection.xyz);
                // Faces turned towards the light get a dim tint; edges towards it get the rim.
                half facing = saturate((dot(n, l) + _RimWrap) / (1.0 + _RimWrap));
                half fresnel = pow(1.0 - saturate(dot(n, v)), _RimPower);
                half3 color = lerp(_BaseColor.rgb, _ShadeColor.rgb, facing) + _RimColor.rgb * fresnel * facing;
                return half4(color, 1);
            }
            ENDHLSL
        }

        // Lets the plants cast shadows on the sill (from the city glow, the neon spill and the room
        // light), so they stand on it instead of floating.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };

            float4 vert(Attributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirection = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirection = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
