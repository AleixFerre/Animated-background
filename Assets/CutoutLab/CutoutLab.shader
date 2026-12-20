// CutoutLab (Assets/CutoutLab): the ground truth of the test person and the view of each cut-out.
//  Pass 0  truth: Resources/TestPerson.png -> its alpha, with the same green key as the test feed
//          (PersonComposite.shader, pass 4), at the frame's resolution.
//  Pass 1  view: _MainTex = camera frame (sRGB values in a linear texture), _Matte = a cut-out.
//          Writes linear colour (into an sRGB target): the person over a background (_Mode 0 the
//          scene picture, 2 green, 3 checkerboard), the matte alone (1) or the error against the
//          truth (4: red where it keeps background, blue where it loses the person).
//  Pass 2  stabilise (improved MODNet): _MainTex = new mask, _PrevRaw = the network's previous
//          mask, _History = previous result, _Guide / _PrevGuide = this and the previous network
//          input. The new mask goes through at once where the image changed colour (something
//          moved) or where the network says the same new thing two frames running (a real
//          change). Elsewhere, a mask that flips from one frame to the next (a chair behind
//          flickering) only moves slowly.
//  Pass 3  fuse: _MainTex = mask, _Selfie = MediaPipe Selfie's person probability. Keeps the mask
//          only where MediaPipe sees a person nearby (it removes background the mask let in).
//  Pass 4  move: _MainTex = Resources/TestPerson.png, scaled and moved by _PersonRect (scale xy,
//          offset zw, in frame uv); pure green outside it, so the key sees no person there.
//  Pass 5  band: _MainTex = truth -> red: truth, green: 1 within _BandRadius pixels of the
//          contour (where the truth crosses 0.5), for the edge error.
Shader "Hidden/MatteStudio/CutoutLab"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    sampler2D _Matte;
    sampler2D _Truth;
    sampler2D _Background;
    float _Mode;
    float4 _ViewSize; // width, height of the target in pixels
    sampler2D _History;
    sampler2D _PrevRaw;
    sampler2D _Guide;
    sampler2D _PrevGuide;
    sampler2D _Selfie;
    float4 _GuideTexel; // 1/width, 1/height of _Guide
    float4 _Stabilize;  // slow rate, motion threshold, rate per unit of motion above it, network agreement scale
    float4 _SelfieTexel; // 1/width, 1/height of _Selfie
    float4 _Fuse;        // selfie probability where the mask starts to be kept, where it is fully kept

    float4 _PersonRect;
    float4 _TruthTexel; // 1/width, 1/height of the truth
    float _BandRadius;

    float Luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

    float4 FragTruth(v2f_img i) : SV_Target
    {
        float3 p = tex2D(_MainTex, i.uv).rgb;
        float a = saturate(1 - (p.g - max(p.r, p.b)));
        a = p.g > 0.99 && max(p.r, p.b) < 0.01 ? 0 : a;
        return a.xxxx;
    }

    float4 FragView(v2f_img i) : SV_Target
    {
        float3 cam = GammaToLinearSpace(tex2D(_MainTex, i.uv).rgb);
        float a = tex2D(_Matte, i.uv).r;
        if (_Mode < 0.5)
            return float4(lerp(tex2D(_Background, i.uv).rgb, cam, a), 1);
        if (_Mode < 1.5)
            return float4(GammaToLinearSpace(a.xxx), 1);
        if (_Mode < 2.5)
            return float4(lerp(float3(0, 1, 0), cam, a), 1);
        if (_Mode < 3.5)
        {
            float2 cell = floor(i.uv * _ViewSize.xy / 16);
            float check = fmod(cell.x + cell.y, 2) < 1 ? 0.18 : 0.32;
            return float4(lerp(check.xxx, cam, a), 1);
        }
        float t = tex2D(_Truth, i.uv).r;
        float extra = saturate(a - t), missing = saturate(t - a);
        float3 dim = cam * 0.35;
        return float4(dim * (1 - max(extra, missing)) + extra * float3(1, 0.1, 0.1) + missing * float3(0.15, 0.4, 1), 1);
    }

    float4 FragStabilize(v2f_img i) : SV_Target
    {
        float m = tex2D(_MainTex, i.uv).r;
        float h = tex2D(_History, i.uv).r;
        float previous = tex2D(_PrevRaw, i.uv).r;
        // Largest colour change around this texel (5x5 texels, every other one): a moving hand or
        // head changes the image there even against a background as dark as the hair; a still
        // chair only has sensor noise.
        float motion = 0;
        [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                float2 uv = i.uv + float2(x, y) * 2 * _GuideTexel.xy;
                float3 d = abs(tex2D(_Guide, uv).rgb - tex2D(_PrevGuide, uv).rgb);
                motion = max(motion, max(d.r, max(d.g, d.b)));
            }
        float moved = saturate((motion - _Stabilize.y) * _Stabilize.z);
        // The network agrees with itself (this frame and the last) on something new: a real change.
        float agrees = saturate(1 - abs(m - previous) * _Stabilize.w) * saturate(abs(m - h) * 3);
        float rate = lerp(_Stabilize.x, 1, max(moved, agrees));
        return lerp(h, m, rate).xxxx;
    }

    float4 FragFuse(v2f_img i) : SV_Target
    {
        float m = tex2D(_MainTex, i.uv).r;
        // Largest selfie probability nearby (a few texels of margin, so hair and hands at the
        // edge of MediaPipe's coarse mask are not cut).
        float s = 0;
        [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
                s = max(s, tex2D(_Selfie, i.uv + float2(x, y) * 3 * _SelfieTexel.xy).r);
        return (m * smoothstep(_Fuse.x, _Fuse.y, s)).xxxx;
    }

    float4 FragMove(v2f_img i) : SV_Target
    {
        float2 p = (i.uv - _PersonRect.zw) / _PersonRect.xy;
        if (any(p < 0) || any(p > 1)) return float4(0, 1, 0, 1);
        return tex2D(_MainTex, p);
    }

    float4 FragBand(v2f_img i) : SV_Target
    {
        float t = tex2D(_MainTex, i.uv).r;
        bool inside = false, outside = false;
        int r = (int)_BandRadius;
        for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                bool p = tex2Dlod(_MainTex, float4(i.uv + float2(x, y) * _TruthTexel.xy, 0, 0)).r > 0.5;
                inside = inside || p;
                outside = outside || !p;
            }
        return float4(t, inside && outside ? 1 : 0, 0, 1);
    }
    ENDCG

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off

        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragTruth
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragView
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragStabilize
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragFuse
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragMove
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma target 3.5
            #pragma fragment FragBand
            ENDCG }
    }
}
