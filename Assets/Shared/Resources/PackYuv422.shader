// Convierte la imagen de salida a YUV 4:2:2 de 8 bits en la GPU para la cámara virtual de Linux
// (YUYV) y macOS (UYVY, '2vuy'). Cada píxel del destino (la mitad de ancho) guarda dos píxeles
// de la imagen: (Y0, U, Y1, V) o (U, Y0, V, Y1). Así la lectura de la GPU ocupa la mitad que en
// RGBA y la CPU no convierte nada. BT.601 de rango limitado, como una webcam.
// En Resources/ para que entre en las builds y se encuentre con Resources.Load (YuvPacker).
Shader "Hidden/MatteStudio/PackYuv422"
{
    Properties
    {
        _MainTex ("Output", 2D) = "black" {}
        _Uyvy ("UYVY order", Float) = 0
    }

    SubShader
    {
        ZTest Always
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize; // 1/ancho y 1/alto de la imagen de salida
            float _Uyvy;

            // La textura de salida es sRGB y al leerla llega en lineal: se vuelve a los bytes sRGB.
            float3 ToSrgb(float3 c)
            {
                return saturate(float3(LinearToGammaSpaceExact(c.r), LinearToGammaSpaceExact(c.g), LinearToGammaSpaceExact(c.b)));
            }

            float Luma(float3 c) { return (16.0 + dot(c, float3(65.481, 128.553, 24.966))) / 255.0; }

            fixed4 frag(v2f_img i) : SV_Target
            {
                // Las cámaras quieren las filas de arriba abajo, y la lectura de la GPU de Unity
                // empieza por abajo: se voltea aquí.
                float2 uv = float2(i.uv.x, 1.0 - i.uv.y);
                float half_texel = 0.5 * _MainTex_TexelSize.x;
                float3 a = ToSrgb(tex2D(_MainTex, uv - float2(half_texel, 0)).rgb);
                float3 b = ToSrgb(tex2D(_MainTex, uv + float2(half_texel, 0)).rgb);
                float3 m = 0.5 * (a + b); // el color, compartido por los dos píxeles
                float u = (128.0 + dot(m, float3(-37.797, -74.203, 112.0))) / 255.0;
                float v = (128.0 + dot(m, float3(112.0, -93.786, -18.214))) / 255.0;
                float4 yuyv = float4(Luma(a), u, Luma(b), v);
                return _Uyvy > 0.5 ? yuyv.yxwz : yuyv;
            }
            ENDCG
        }
    }
}
