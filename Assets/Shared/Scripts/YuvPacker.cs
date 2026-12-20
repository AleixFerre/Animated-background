using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>
/// Pasa la imagen de salida a YUV 4:2:2 en la GPU (shader Resources/PackYuv422) para las cámaras
/// virtuales de Linux y macOS: devuelve una textura de la mitad de ancho cuyos bytes, leídos con
/// AsyncGPUReadback, ya son el fotograma tal cual lo quiere la cámara, con las filas de arriba
/// abajo. 1280x720 son 1,8 MB por fotograma en vez de 3,7 MB en RGBA.
/// </summary>
public static class YuvPacker
{
    static readonly int UyvyId = Shader.PropertyToID("_Uyvy");
    static Material _material;
    static RenderTexture _packed;

    /// <summary>Añade la conversión a <paramref name="command"/>. Null si falta el shader.</summary>
    /// <param name="uyvy">false: YUYV (Linux). true: UYVY, el '2vuy' de macOS.</param>
    public static RenderTexture Pack(CommandBuffer command, RenderTexture output, bool uyvy)
    {
        if (_material == null)
        {
            var shader = Resources.Load<Shader>("PackYuv422");
            if (shader == null) return null;
            _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        }
        int width = output.width / 2, height = output.height;
        if (_packed == null || _packed.width != width || _packed.height != height)
        {
            if (_packed != null) { _packed.Release(); Object.Destroy(_packed); }
            // UNorm (no sRGB): los bytes se escriben tal cual los calcula el shader.
            _packed = new RenderTexture(width, height, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
            {
                name = "Virtual Camera YUV 4:2:2",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.DontSave,
            };
            _packed.Create();
        }
        _material.SetFloat(UyvyId, uyvy ? 1f : 0f);
        command.Blit(output, _packed, _material);
        return _packed;
    }
}
