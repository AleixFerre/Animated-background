// Waterfall falling off an island into the void. Two layers of the same streak texture
// scroll down at different speeds (so the pattern never visibly repeats), the stream
// widens towards the bottom and fades out there, where the mist hides the end.
// Scrolling is done here with _Time, so no script has to touch the material.
Shader "FloatingIslands/Waterfall"
{
    Properties
    {
        _BaseMap ("Streaks (alpha = water)", 2D) = "white" {}
        [HDR] _BaseColor ("Color", Color) = (0.93, 0.98, 1, 1)
        _ScrollSpeed ("Scroll Speed (UV/s)", Float) = 0.35
        _Repeat ("Texture repeats along the fall", Float) = 2
        _TopWidth ("Width at the top (0..1 of the quad)", Range(0.1, 1)) = 0.6
        _FadeBottom ("Bottom fade length (0..1)", Range(0.01, 1)) = 0.45
        _FadeTop ("Top fade length (0..1)", Range(0.001, 0.3)) = 0.02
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

        Blend SrcAlpha OneMinusSrcAlpha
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
                float _ScrollSpeed;
                float _Repeat;
                float _TopWidth;
                float _FadeBottom;
                float _FadeTop;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // uv.y = 1 at the lip, 0 at the bottom. Narrow at the lip, full width below.
                float width = lerp(1.0, _TopWidth, input.uv.y);
                float u = saturate((input.uv.x - 0.5) / width + 0.5);
                float t = _Time.y * _ScrollSpeed;

                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(u, input.uv.y * _Repeat + t));
                half4 b = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(1.0 - u, input.uv.y * _Repeat * 0.6 + t * 1.4 + 0.37));
                half4 color = (a * 0.6 + b * 0.4) * _BaseColor;

                color.a *= smoothstep(0.0, _FadeBottom, input.uv.y) * smoothstep(1.0, 1.0 - _FadeTop, input.uv.y);
                return color;
            }
            ENDHLSL
        }
    }
}
