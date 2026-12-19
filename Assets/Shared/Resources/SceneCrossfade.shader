// Draws the last frame of the previous scene over the new one with alpha _Alpha (SceneTransition).
// In Resources/ so that it is included in builds and found with Resources.Load.
Shader "Hidden/AnimatedBackground/SceneCrossfade"
{
    Properties
    {
        _MainTex ("Previous scene", 2D) = "black" {}
        _Alpha ("Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Alpha;

            fixed4 frag(v2f_img i) : SV_Target
            {
                return fixed4(tex2D(_MainTex, i.uv).rgb, _Alpha);
            }
            ENDCG
        }
    }
}
