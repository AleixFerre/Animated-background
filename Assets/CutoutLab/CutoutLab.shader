// CutoutLab (Assets/CutoutLab): the ground truth of the test person and the view of each cut-out.
//  Pass 0  truth: Resources/TestPerson.png -> its alpha, with the same green key as the test feed
//          (PersonComposite.shader, pass 4), at the frame's resolution.
//  Pass 1  view: _MainTex = camera frame (sRGB values in a linear texture), _Matte = a cut-out.
//          Writes linear colour (into an sRGB target): the person over a background (_Mode 0 the
//          scene picture, 2 green, 3 checkerboard), the matte alone (1) or the error against the
//          truth (4: red where it keeps background, blue where it loses the person).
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
    }
}
