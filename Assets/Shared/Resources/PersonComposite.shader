// The person over the scene, lit by it (PersonCompositor). The cut-out (alpha at 1280x720) comes from
// a video matting network (PersonSegmenter: Robust Video Matting); the lighting uses a normal guessed
// from the blurred cut-out.
//  Pass 0  blur: 3x3 gaussian at _BlurTexel (used to downsample the scene and the matte).
//  Pass 1  composite: _MainTex = scene, writes scene with the relit person over it.
//  Pass 2  camera feed: webcam -> frame (16:9 crop, vertical flip if needed, filtered resize).
//  Pass 3  test person feed: Resources/TestPerson.png (a person over pure green) over a room wall,
//          as if it were a webcam image; the network then has to find the person like in a real one.
// The frame keeps the camera's sRGB-encoded values (like the WebCamTexture), in a linear texture.
// In Resources/ so that it is included in builds and found with Resources.Load.
Shader "Hidden/AnimatedBackground/PersonComposite"
{
    Properties
    {
        _MainTex ("Source", 2D) = "black" {}
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    sampler2D _CamTex;
    sampler2D _Matte;      // the network's cut-out (alpha), 1280x720
    sampler2D _SceneBlur;
    sampler2D _SceneEnv;   // the scene at 16x9: only broad colours, for the environment tint
    sampler2D _MatteSoft;
    sampler2D _MatteWide;
    float4 _FeedRect;      // camera feed: uv scale (xy) and offset (zw)
    sampler2D _Backdrop;   // test person feed: background behind the person (if _TestFeed.x = 1)
    float4 _TestFeed;      // backdrop amount (0: a plain wall), sensor noise, noise seed, 1: backdrop is sRGB
    float4 _BlurTexel;
    float4 _KeyDir;
    float4 _KeyColor;
    float4 _ParamsA;       // whiteBalance, exposure, exposureReference, keyShading
    float4 _ParamsB;       // environmentTint, rim, lightWrap, -
    float4 _ExposureRange; // min, max
    float _CamGamma;       // 1: the camera image is sRGB-encoded and the project is linear

    float Luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

    float3 ToLinear(float3 c)
    {
        return _CamGamma > 0.5 ? GammaToLinearSpace(c) : c;
    }

    float4 FragBlur(v2f_img i) : SV_Target
    {
        float2 t = _BlurTexel.xy * 1.5;
        float4 c = tex2D(_MainTex, i.uv) * 4;
        c += (tex2D(_MainTex, i.uv + float2(t.x, 0)) + tex2D(_MainTex, i.uv - float2(t.x, 0)) +
              tex2D(_MainTex, i.uv + float2(0, t.y)) + tex2D(_MainTex, i.uv - float2(0, t.y))) * 2;
        c += tex2D(_MainTex, i.uv + t) + tex2D(_MainTex, i.uv - t) +
             tex2D(_MainTex, i.uv + float2(t.x, -t.y)) + tex2D(_MainTex, i.uv + float2(-t.x, t.y));
        return c / 16;
    }

    float4 FragComposite(v2f_img i) : SV_Target
    {
        float2 uv = i.uv;
        float4 scene = tex2D(_MainTex, uv);
        float a = tex2D(_Matte, uv).r;
        if (a < 0.002) return scene;
        float3 cam = ToLinear(tex2D(_CamTex, uv).rgb);

        // Scene average (9 taps of the very blurred scene): white balance and exposure.
        float3 avg = 0;
        [unroll] for (int y = 0; y < 3; y++)
            [unroll] for (int x = 0; x < 3; x++)
                avg += tex2Dlod(_SceneBlur, float4(0.2 + 0.3 * x, 0.2 + 0.3 * y, 0, 0)).rgb;
        avg /= 9;
        float lum = max(Luma(avg), 0.02);
        float3 tint = clamp(avg / lum, 0.55, 1.8);
        float3 balance = lerp(1, tint, _ParamsA.x);
        float expo = lerp(1, clamp(lum / _ParamsA.z, _ExposureRange.x, _ExposureRange.y), _ParamsA.y);

        // Normal guessed from the cut-out: the wide blur as a height field, so the body bulges
        // towards the camera and tilts outwards at the silhouette.
        // Differences over two texels: over one, the bilinear creases of the 80x45 matte show
        // as rings on the face.
        float2 tw = float2(2.0 / 80, 2.0 / 45);
        float2 grad = float2(tex2D(_MatteWide, uv + float2(tw.x, 0)).r - tex2D(_MatteWide, uv - float2(tw.x, 0)).r,
                             tex2D(_MatteWide, uv + float2(0, tw.y)).r - tex2D(_MatteWide, uv - float2(0, tw.y)).r);
        float3 n = normalize(float3(-grad * 1.25, 1));
        float3 l = normalize(_KeyDir.xyz);
        float edge = saturate(length(n.xy) * 2.5);

        // Side towards the key light brighter, the far side darker; the middle (facing the
        // camera) stays as the camera saw it whatever the light's direction.
        float shade = max(0.35, 1 + _ParamsA.w * (dot(n, l) - l.z) * 1.6);
        // Each side picks up the colour of the scene in the direction it faces: from the 16x9
        // scene, so it is the broad colour of that side and not the islands or trees right there
        // (they printed as green and orange patches on the face).
        float3 env = tex2D(_SceneEnv, saturate(uv + n.xy * 0.35)).rgb;
        // Only a hint of that colour: strongly coloured surroundings (a green island) tinted
        // the skin green on that side, which reads as wrong, not as light.
        float3 envTint = clamp((env / max(Luma(env), 0.02)) / tint, 0.85, 1.2);
        float3 color = cam * balance * expo * shade * lerp(1, envTint, _ParamsB.x * edge);

        // Rim light in the key colour, along the contour on the side it comes from.
        // Thin band just inside the silhouette (the soft matte drops below 1 there).
        float soft = tex2D(_MatteSoft, uv).r;
        float contour = saturate(1 - soft);
        contour *= contour;
        float2 side = length(n.xy) > 1e-3 ? normalize(n.xy) : 0;
        float facing = saturate(dot(side, normalize(l.xy + 1e-4))) * saturate(length(l.xy) * 1.5);
        color += _KeyColor.rgb * (_ParamsB.y * contour * facing * saturate(lum * 2.5 + 0.1));

        // Light wrap: light from a brighter background spills over the contour. It only adds
        // light (a plain blend turned dark edges into a pale halo over dark backgrounds).
        float3 behind = tex2D(_SceneBlur, uv).rgb;
        color += max(0, behind - color) * (contour * _ParamsB.z);

        return float4(lerp(scene.rgb, color, a), 1);
    }

    // 2x2 bilinear taps a quarter of an output texel apart: a box filter for resizes of up to 2x.
    float4 FragFeedCamera(v2f_img i) : SV_Target
    {
        float2 uv = _FeedRect.zw + i.uv * _FeedRect.xy;
        float2 t = _BlurTexel.xy * 0.25 * abs(_FeedRect.xy);
        float3 c = tex2D(_MainTex, uv + float2(-t.x, -t.y)).rgb + tex2D(_MainTex, uv + float2(t.x, -t.y)).rgb +
                   tex2D(_MainTex, uv + float2(-t.x, t.y)).rgb + tex2D(_MainTex, uv + float2(t.x, t.y)).rgb;
        return float4(c / 4, 1);
    }

    float4 FragFeedTestPerson(v2f_img i) : SV_Target
    {
        float3 p = tex2D(_MainTex, i.uv).rgb;
        // Colour-difference key on pure green, and the green taken out of the edge pixels.
        float a = saturate(1 - (p.g - max(p.r, p.b)));
        a = p.g > 0.99 && max(p.r, p.b) < 0.01 ? 0 : a;
        float3 person = saturate((p - (1 - a) * float3(0, 1, 0)) / max(a, 0.05));
        person.g = min(person.g, max(person.r, person.b) * 1.05);
        // A plain room wall: warm grey, a little lighter at the top, darker in the corners (or a
        // given background, for the numeric test).
        float2 c = i.uv - 0.5;
        float3 wall = float3(0.62, 0.6, 0.56) * (0.85 + 0.2 * i.uv.y) * (1 - 0.35 * dot(c, c));
        float3 backdrop = tex2D(_Backdrop, i.uv).rgb;
        wall = lerp(wall, _TestFeed.w > 0.5 ? LinearToGammaSpace(backdrop) : backdrop, _TestFeed.x);
        // Sensor noise that changes every frame, like a webcam's.
        float n = frac(sin(dot(i.uv * 1000 + _TestFeed.z, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
        return float4(saturate(lerp(wall, person, a) + n * _TestFeed.y), 1);
    }

    ENDCG

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off

        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragBlur
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragComposite
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragFeedCamera
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragFeedTestPerson
            ENDCG }
    }
}
