// Hand-painted look for the islands (rock, grass and stones). The colour is painted into the
// mesh's vertex colours (sRGB) by the Blender generator, with ambient occlusion in alpha; this
// shader only lights it the way a painter would: a soft two-tone ramp from a warm lit side to
// a cool lilac shade (never black), AO only on the ambient part, a warm rim where the sun
// grazes the edges and a faint object-space brush noise so flat planes don't look printed.
// Object space, so nothing swims while the islands bob.
Shader "FloatingIslands/PaintedTerrain"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        [HDR] _ShadowColor ("Shade colour (ambient floor)", Color) = (0.42, 0.38, 0.55, 1)
        _DirectStrength ("Sun strength", Range(0, 2)) = 1
        _AmbientStrength ("Sky ambient strength", Range(0, 2)) = 0.35
        _RampCenter ("Ramp centre (N.L)", Range(-1, 1)) = 0.05
        _RampSoftness ("Ramp softness", Range(0.01, 1)) = 0.35
        _AOStrength ("Ambient occlusion", Range(0, 1)) = 0.85
        [HDR] _RimColor ("Rim colour", Color) = (1, 0.85, 0.65, 1)
        _RimPower ("Rim power", Range(1, 8)) = 4
        _RimStrength ("Rim strength", Range(0, 1)) = 0.25
        _BrushScale ("Brush noise scale (1/m)", Float) = 1.6
        _BrushStrength ("Brush noise strength", Range(0, 0.5)) = 0.08
        _Saturation ("Saturation", Range(0, 2)) = 1
        _ShadowStrength ("Cast shadow strength", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half4 _ShadowColor;
            half _DirectStrength;
            half _AmbientStrength;
            half _RampCenter;
            half _RampSoftness;
            half _AOStrength;
            half4 _RimColor;
            half _RimPower;
            half _RimStrength;
            float _BrushScale;
            half _BrushStrength;
            half _Saturation;
            half _ShadowStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionOS = input.positionOS.xyz;
                o.color = input.color;
                return o;
            }

            float hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float noise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash3(i + float3(0, 0, 0)), hash3(i + float3(1, 0, 0)), f.x),
                                 lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x),
                                 lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Vertex colours are painted in sRGB.
                half3 albedo = SRGBToLinear(input.color.rgb) * _Tint.rgb;
                half grey = dot(albedo, half3(0.299, 0.587, 0.114));
                albedo = max(0, lerp(grey.xxx, albedo, _Saturation));
                half ao = lerp(1.0, input.color.a, _AOStrength);

                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half ndl = dot(n, light.direction);
                half lit = smoothstep(_RampCenter - _RampSoftness, _RampCenter + _RampSoftness, ndl);
                // Cast shadows (trees on the grass, ledges and the upper tier on the cliffs)
                // fold into the same ramp, so a shadow is the same lilac shade as a turned face.
                lit *= lerp(1.0, light.shadowAttenuation, _ShadowStrength);

                half3 ambient = (_ShadowColor.rgb + SampleSH(n) * _AmbientStrength) * ao;
                half3 direct = light.color * (lit * _DirectStrength) * lerp(0.75, 1.0, ao);
                half3 color = albedo * (ambient + direct);

                half rim = pow(1.0 - saturate(dot(n, v)), _RimPower) * saturate(ndl * 0.5 + 0.5);
                color += _RimColor.rgb * albedo * rim * _RimStrength;

                // Brush: two octaves of soft noise, stretched a little vertically like strokes.
                float3 q = input.positionOS * _BrushScale * float3(1, 0.6, 1);
                half brush = noise3(q) * 0.65 + noise3(q * 2.7 + 11.3) * 0.35;
                color *= 1.0 + (brush - 0.5) * 2.0 * _BrushStrength;
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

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

            half frag() : SV_Target { return 0; }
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
