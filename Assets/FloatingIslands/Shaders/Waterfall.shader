// Stylised waterfall, as in painted floating-island art: flat toon bands (saturated sides, an
// aqua body, a lighter core) crossed by crisp white streaks that slide down in long dashes, a
// chunky white foam band at the lip with a broken rounded edge, and an end where the sheet
// thins out into spray (body first, the white streaks a little later).
// The builder's ribbon mesh carries everything else: uv.x across (0..1), uv.y from 1 at its
// start on the stream to 0 at the bottom (by distance), uv2.x = foam (1 on the stream and over
// the lip, 0 once falling), uv2.y = how far into its thinning end it is (0 above _ErodeStart, 1 at the
// very end; 0 everywhere for a fall that ends in a pool) and vertex alpha fades its start in on
// the stream. Everything moves with _Time: no script touches the material.
Shader "FloatingIslands/Waterfall"
{
    Properties
    {
        _BaseMap ("Streaks (alpha)", 2D) = "white" {}
        _CellMap ("Cells (alpha: foam edge)", 2D) = "white" {}
        [HDR] _BodyColor ("Body", Color) = (0.52, 0.8, 0.88, 1)
        [HDR] _SideColor ("Sides", Color) = (0.37, 0.69, 0.79, 1)
        [HDR] _CoreColor ("Core", Color) = (0.84, 0.95, 0.97, 1)
        [HDR] _FoamColor ("Foam", Color) = (0.93, 0.98, 1, 1)
        _ScrollSpeed ("Scroll speed (UV/s)", Float) = 0.35
        _Repeat ("Texture repeats along the fall", Float) = 2.4
        _Opacity ("Body opacity", Range(0, 1)) = 0.92
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        // Its first metre lies just above the stream: pull it a hair towards the camera so the
        // two never fight in the depth buffer as the island bobs.
        Offset -1, -1

        Pass
        {
            Name "Unlit"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_CellMap); SAMPLER(sampler_CellMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _CellMap_ST;
                half4 _BodyColor;
                half4 _SideColor;
                half4 _CoreColor;
                half4 _FoamColor;
                float _ScrollSpeed;
                float _Repeat;
                half _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                o.data = input.uv2;
                o.color = input.color;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float u = input.uv.x;
                float v = input.uv.y;
                float t = _Time.y * _ScrollSpeed;

                // Body, in flat toon bands: saturated sides, the aqua body and a lighter core
                // whose edges wobble, crossed by crisp white streaks that slide down in long
                // dashes (all procedural, so they stay sharp at any distance).
                float y = v * _Repeat + t;
                half a = sin(u * 23.0 + sin(y * 2.1 + u * 7.0) * 0.9);
                half b = sin(u * 41.0 - sin(y * 1.3 + u * 3.0) * 1.4 + 1.7);
                half dash = sin(y * 4.3 + u * 13.0) * 0.5 + 0.5;
                half s = (a * 0.6 + b * 0.4) * 0.5 + 0.5 + (dash - 0.5) * 0.3;
                half centre = 1.0 - abs(u - 0.5) * 2.0;
                half wob = (a * 0.5 + b * 0.5) * 0.07;
                half3 rgb = lerp(_SideColor.rgb, _BodyColor.rgb, smoothstep(0.2, 0.26, centre + wob));
                rgb = lerp(rgb, _CoreColor.rgb, smoothstep(0.62, 0.68, centre + wob) * 0.7);
                half streak = smoothstep(0.66, 0.71, s) * smoothstep(0.05, 0.3, centre);
                rgb = lerp(rgb, _FoamColor.rgb, streak * 0.85);

                // Foam band at the lip with a chunky, rounded lower edge drifting down.
                half cellFoam = SAMPLE_TEXTURE2D(_CellMap, sampler_CellMap, float2(u * 0.6, v * _Repeat * 2.5 + t * 0.6)).a;
                // Not a solid white block: the streaks still show faintly through it, and its edge
                // is broken and soft.
                half foam = smoothstep(0.42, 0.6, input.data.x + (cellFoam - 0.5) * 0.3);
                rgb = lerp(rgb, _FoamColor.rgb, foam * (0.88 - 0.12 * streak));

                // End: the sheet thins out into spray. The body fades first and turns paler (more
                // air in it); the white streaks last a little longer and break into dashes, so the
                // water seems to scatter rather than end at an edge. No holes cut into it.
                half end = input.data.y;
                half aerate = smoothstep(0.0, 0.7, end);
                rgb = lerp(rgb, _CoreColor.rgb, aerate * 0.45);
                half body = 1.0 - smoothstep(0.05, 0.85, end);
                half spray = streak * (1.0 - smoothstep(0.35, 1.0, end)) * lerp(1.0, smoothstep(0.35, 0.6, dash), aerate);
                half keep = max(body, spray);

                half edge = smoothstep(0.0, 0.08, u) * smoothstep(1.0, 0.92, u);
                half alpha = lerp(_Opacity, 1.0, foam) * edge * keep * input.color.a;
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
