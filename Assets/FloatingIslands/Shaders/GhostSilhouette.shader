// The see-through whale far behind the islands: one even, semi-transparent body lit by the sun.
// A first pass writes only depth, so the blended pass draws just the nearest surface and the
// fins and the far side never show through the body. (URP Lit can't keep depth writes on a
// transparent material: its validation turns them off again on every reimport.)
Shader "FloatingIslands/GhostSilhouette"
{
    Properties
    {
        _BaseColor ("Color (alpha = opacity)", Color) = (0.35, 0.45, 0.63, 0.35)
        _Ambient ("Ambient", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half _Ambient;
        CBUFFER_END
        ENDHLSL

        // URP draws SRPDefaultUnlit before UniversalForward for each object.
        Pass
        {
            Name "DepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                Light sun = GetMainLight();
                half diffuse = saturate(dot(normalize(input.normalWS), sun.direction));
                half3 color = _BaseColor.rgb * (_Ambient + (1.0 - _Ambient) * diffuse * sun.color);
                return half4(color, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
