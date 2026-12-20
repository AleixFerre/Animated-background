using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Saca la imagen final (escena + persona) como cámara web "Matte Studio Camera", sin OBS. Esta
/// clase solo elige el sistema; cada uno tiene su archivo:
/// - Windows: <see cref="WindowsVirtualCamera"/> (filtro DirectShow de Unity Capture).
/// - Linux: <see cref="LinuxVirtualCamera"/> (dispositivo v4l2loopback).
/// - macOS: <see cref="MacVirtualCamera"/> (Camera Extension de CoreMediaIO).
///
/// Lo llama <see cref="Supersampler"/> tras cada fotograma. Se elige por el sistema en el que se
/// ejecuta (UNITY_EDITOR_* en el Editor, UNITY_STANDALONE_* en la build), no por la plataforma
/// activa del Editor: un Editor de Mac con Windows como destino sigue usando la cámara de Mac.
/// </summary>
public static class VirtualCamera
{
    /// <summary>Envía <paramref name="output"/> a la cámara virtual (lectura asíncrona de la GPU).</summary>
    public static void Send(CommandBuffer command, RenderTexture output)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        WindowsVirtualCamera.Send(command, output);
#elif UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
        LinuxVirtualCamera.Send(command, output);
#elif UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
        MacVirtualCamera.Send(command, output);
#endif
    }

    /// <summary>
    /// Si alguna aplicación (Teams, Meet, Zoom…) está usando la cámara. Si no lo sabe (el sistema
    /// no lo dice, o la cámara aún no está lista para que la vean) devuelve true, para que se siga
    /// dibujando.
    /// </summary>
    public static bool HasConsumer
    {
        get
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return WindowsVirtualCamera.HasConsumer;
#elif UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
            return LinuxVirtualCamera.HasConsumer;
#elif UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
            return MacVirtualCamera.HasConsumer;
#else
            return true;
#endif
        }
    }
}
