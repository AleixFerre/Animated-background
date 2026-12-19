// Night facade for the real building meshes (Art/Buildings): flat wall with a procedural grid of
// windows. The meshes carry baked facade data (see Art/CREDITS.md): UV0 = position on the facade
// relative to its centre, UV1 = half size of the facade, both in model units (0 = not a wall), so
// whole windows fit each facade panel and setbacks, at any object scale. Floors line up on the
// whole building (object height). Every building rolls its own cell size, window shape, how many
// windows are lit and how warm/cyan they are; lit windows come in clusters (offices, whole
// floors), and a few cells re-roll their state every so often, with no script. A height fog
// blends the lower floors into the horizon glow.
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
        _Margin ("Facade Margin (m)", Float) = 1
        _LitFraction ("Lit Fraction", Range(0, 1)) = 0.2
        _CoolFraction ("Cool Fraction", Range(0, 1)) = 0.18
        _DynamicFraction ("Toggling Fraction", Range(0, 1)) = 0.04
        _TogglePeriod ("Toggle Period (s)", Float) = 25
        _Variation ("Per-building Variation", Range(0, 1)) = 1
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
            float _Variation;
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
                float2 facade : TEXCOORD0;
                float2 facadeHalf : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalOS : TEXCOORD0;
                float2 p : TEXCOORD1;        // meters: x from the facade centre, y from the object origin
                float4 bounds : TEXCOORD2;   // meters: facade half width, facade bottom, facade top, unused
                float worldY : TEXCOORD3;
                float seed : TEXCOORD4;
                float facadeKey : TEXCOORD5;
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
                float3 scale = float3(length(m._m00_m10_m20), length(m._m01_m11_m21), length(m._m02_m12_m22));
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalOS = input.normalOS;
                // Horizontal facade axis is perpendicular to the normal in the xz plane.
                float2 n = normalize(input.normalOS.xz + 1e-5);
                float sx = length(float2(-n.y * scale.x, n.x * scale.z));
                float y = input.positionOS.y * scale.y;
                float centerY = (input.positionOS.y - input.facade.y) * scale.y;
                float halfY = input.facadeHalf.y * scale.y;
                output.p = float2(input.facade.x * sx, y);
                output.bounds = float4(input.facadeHalf.x * sx, centerY - halfY, centerY + halfY, 0);
                output.worldY = TransformObjectToWorld(input.positionOS.xyz).y;
                // Each building gets its own pattern from where it stands.
                output.seed = Hash(m._m03_m23 * 0.37) * 97.0;
                output.facadeKey = Hash(input.facadeHalf * 7.31 + n * 13.7 + centerY * 0.013) * 53.0;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalOS);
                half3 color = _WallColor.rgb;

                if (abs(n.y) < 0.5 && input.bounds.x > 0.0) // roofs and slanted faces stay plain
                {
                    float seed = input.seed;
                    float v = _Variation;
                    // Per-building look: tighter or looser grids, slits or wide panes.
                    float2 cellSize = _CellSize.xy * float2(lerp(1.0, lerp(0.7, 1.45, Hash(seed + 1.3)), v),
                                                            lerp(1.0, lerp(0.85, 1.2, Hash(seed + 2.7)), v));
                    float2 windowSize = saturate(_WindowSize.xy * float2(lerp(1.0, lerp(0.6, 1.7, Hash(seed + 3.1)), v),
                                                                         lerp(1.0, lerp(0.75, 1.3, Hash(seed + 4.9)), v)));
                    windowSize = min(windowSize, 0.9);
                    float litFraction = _LitFraction * lerp(1.0, lerp(0.5, 1.5, Hash(seed + 5.3)), v);
                    float coolFraction = _CoolFraction * lerp(1.0, lerp(0.0, 3.0, Hash(seed + 6.1) * Hash(seed + 6.7)), v);

                    float2 cell = input.p / cellSize;
                    float2 id = floor(cell);
                    float2 f = cell - id;

                    // Anti-aliased rectangle: edges fade over one pixel instead of stair-stepping.
                    float2 d = abs(f - 0.5) - windowSize * 0.5;
                    float2 aa = max(fwidth(cell), 1e-4);
                    float2 rect = saturate(0.5 - d / aa);
                    float mask = rect.x * rect.y;

                    // Only whole cells inside the facade (minus a margin) get a window.
                    float2 lo = id * cellSize;
                    float2 hi = lo + cellSize;
                    float fits = step(-input.bounds.x + _Margin, lo.x) * step(hi.x, input.bounds.x - _Margin)
                               * step(input.bounds.y + _Margin, lo.y) * step(hi.y, input.bounds.z - _Margin * 0.5);
                    mask *= fits;

                    float2 key = id + seed + input.facadeKey;
                    float rLit = Hash(key);
                    float rDynamic = Hash(key + 17.3);
                    float rPhase = Hash(key + 41.7);
                    float rTint = Hash(key + 5.9);
                    float rLevel = Hash(key + 88.1);

                    // Lit windows cluster: blocks of a few cells (an office) share a mood, and
                    // some whole floors are dark.
                    float block = Hash(floor(id / float2(3.0, 2.0)) + seed * 1.7 + input.facadeKey);
                    float floorDark = step(Hash(float2(id.y, seed)), 0.2);
                    float p = litFraction * lerp(0.3, 1.9, block) * lerp(1.0, 0.2, floorDark);

                    float lit = step(rLit, p);
                    if (rDynamic < _DynamicFraction)
                    {
                        // Re-roll once per period; periods and phases differ per window so
                        // the switches are spread out in time.
                        float period = _TogglePeriod * (1.0 + rPhase);
                        float slot = floor(_Time.y / period + rPhase * 7.0);
                        lit = step(Hash(key + slot * 3.17), p * 1.4);
                    }

                    // Offices on a block share a tint; a little brighter towards the ceiling.
                    bool cool = Hash(floor(id / float2(3.0, 2.0)) + seed * 2.3 + 0.5) < coolFraction || rTint < coolFraction * 0.3;
                    half3 litColor = (cool ? _CoolColor.rgb : _WarmColor.rgb) * lerp(0.45, 1.0, rLevel) * lerp(0.85, 1.1, f.y);
                    half3 window = lerp(_WindowOffColor.rgb, litColor, lit);
                    color = lerp(color, window, mask);
                }
                // Faces turned away from the camera axis are a bit darker.
                color *= lerp(_SideShade, 1.0, saturate(abs(n.z) * 1.4 - 0.2));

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
