// Placeholder building facade: flat wall with a procedural grid of windows, about a third
// of them lit (mostly warm, some cyan). A few cells re-roll their state every so often, so
// windows switch on and off without any script or per-window renderer. The grid is laid
// out in meters from each face's center (object position * object scale), so windows keep
// the same size on every cube and never get cut at a facade edge. A height fog blends the
// lower floors into the horizon glow.
Shader "NeonCity/BuildingWindows"
{
    Properties
    {
        _WallColor ("Wall", Color) = (0.09, 0.043, 0.165, 1)
        _WindowOffColor ("Window Off", Color) = (0.12, 0.07, 0.2, 1)
        [HDR] _WarmColor ("Warm Window", Color) = (1, 0.81, 0.48, 1)
        [HDR] _CoolColor ("Cool Window", Color) = (0.47, 0.91, 1, 1)
        _CellSize ("Cell Size (m, xy)", Vector) = (4, 5.5, 0, 0)
        _WindowSize ("Window Size (fraction of cell, xy)", Vector) = (0.5, 0.45, 0, 0)
        _Margin ("Facade Margin (m)", Float) = 1.5
        _LitFraction ("Lit Fraction", Range(0, 1)) = 0.33
        _CoolFraction ("Cool Fraction", Range(0, 1)) = 0.18
        _DynamicFraction ("Toggling Fraction", Range(0, 1)) = 0.04
        _TogglePeriod ("Toggle Period (s)", Float) = 25
        _SideShade ("Side Face Shade", Range(0, 1)) = 0.75
        _FogColor ("Fog Color", Color) = (0.24, 0.086, 0.345, 1)
        _FogTop ("Fog Top (world y)", Float) = 0
        _FogBottom ("Fog Bottom (world y)", Float) = -50
        _FogMax ("Fog Max", Range(0, 1)) = 0.4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _WallColor;
            half4 _WindowOffColor;
            half4 _WarmColor;
            half4 _CoolColor;
            float4 _CellSize;
            float4 _WindowSize;
            float _Margin;
            float _LitFraction;
            float _CoolFraction;
            float _DynamicFraction;
            float _TogglePeriod;
            half _SideShade;
            half4 _FogColor;
            float _FogTop;
            float _FogBottom;
            half _FogMax;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 normalOS : TEXCOORD1;
                float3 scale : TEXCOORD2;
                float worldY : TEXCOORD3;
                float seed : TEXCOORD4;
            };

            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float4x4 m = GetObjectToWorldMatrix();
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionOS = input.positionOS.xyz;
                output.normalOS = input.normalOS;
                output.scale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
                output.worldY = TransformObjectToWorld(input.positionOS.xyz).y;
                // Each building gets its own window pattern from where it stands.
                output.seed = Hash(m._m03_m23 * 0.37) * 97.0;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 n = abs(input.normalOS);
                half3 color = _WallColor.rgb;

                if (n.y < 0.5) // roofs stay plain
                {
                    bool front = n.z > n.x;
                    float2 extent = front ? input.scale.xy : input.scale.zy;
                    float2 p = (front ? input.positionOS.xy : input.positionOS.zy) * extent;

                    float2 cell = p / _CellSize.xy;
                    float2 id = floor(cell);
                    float2 f = cell - id;

                    // Anti-aliased rectangle: edges fade over one pixel instead of stair-stepping.
                    float2 d = abs(f - 0.5) - _WindowSize.xy * 0.5;
                    float2 aa = max(fwidth(cell), 1e-4);
                    float2 rect = saturate(0.5 - d / aa);
                    float mask = rect.x * rect.y;

                    // Only whole cells that fit inside the facade margin get a window.
                    float2 center = (id + 0.5) * _CellSize.xy;
                    float2 fits = step(abs(center) + _CellSize.xy * 0.5, extent * 0.5 - _Margin);
                    mask *= fits.x * fits.y;

                    float2 key = id + input.seed + (front ? 0.0 : 71.0);
                    float rLit = Hash(key);
                    float rDynamic = Hash(key + 17.3);
                    float rPhase = Hash(key + 41.7);
                    float rTint = Hash(key + 5.9);
                    float rLevel = Hash(key + 88.1);

                    float lit = step(rLit, _LitFraction);
                    if (rDynamic < _DynamicFraction)
                    {
                        // Re-roll once per period; periods and phases differ per window so
                        // the switches are spread out in time.
                        float period = _TogglePeriod * (1.0 + rPhase);
                        float slot = floor(_Time.y / period + rPhase * 7.0);
                        lit = step(Hash(key + slot * 3.17), _LitFraction * 1.4);
                    }

                    half3 litColor = (rTint < _CoolFraction ? _CoolColor.rgb : _WarmColor.rgb) * lerp(0.5, 1.0, rLevel);
                    half3 window = lerp(_WindowOffColor.rgb, litColor, lit);
                    color = lerp(color, window, mask);
                    if (!front) color *= _SideShade;
                }

                float fog = saturate((_FogTop - input.worldY) / max(_FogTop - _FogBottom, 1e-3)) * _FogMax;
                color = lerp(color, _FogColor.rgb, fog);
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

            half frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
