#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>
/// Saca la imagen final (escena + persona) como cámara web de Windows, sin OBS. La cámara es el
/// filtro DirectShow de Unity Capture (Tools/VirtualCamera, se registra una vez con
/// el instalador o con Install.bat); aquí solo se le entregan los fotogramas por la memoria compartida que lee
/// ("UnityCapture_Data", con su mutex y sus eventos). Se hace en C#, leyendo la textura con
/// AsyncGPUReadback, así que no depende de la API gráfica (el plugin nativo original solo
/// funciona con DirectX 11).
///
/// Lo llama <see cref="VirtualCamera"/> tras cada fotograma. Mientras ninguna aplicación tenga
/// abierta la cámara no existe la memoria compartida y no se lee nada de la GPU.
/// </summary>
// El estado son handles del sistema: se cierran al salir (Application.quitting).
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
static class WindowsVirtualCamera
{
    // Mismo protocolo que Source/shared.inl de Unity Capture (dispositivo 0).
    const string MutexName = "UnityCapture_Mutx", WantName = "UnityCapture_Want";
    const string SentName = "UnityCapture_Sent", DataName = "UnityCapture_Data";
    const int HeaderSize = 32; // maxSize, width, height, stride, format, resizemode, mirrormode, timeout
    const int FormatUInt8 = 0, ResizeLinear = 1, MirrorDisabled = 0;
    const int TimeoutMs = 1000; // pasado este tiempo sin fotogramas, el filtro avisa de que Unity paró
    const float RetryInterval = 1f;

    static IntPtr _mutex, _want, _sent, _file, _view;
    static float _nextTry;
    static bool _pending, _hooked;
    static byte[] _pixels;
    static readonly Action<AsyncGPUReadbackRequest> OnReadback = Write;

    // Aún no lo sabe: se dibuja siempre.
    public static bool HasConsumer => true;

    public static void Send(CommandBuffer command, RenderTexture output)
    {
        if (_pending || !Open()) return; // un fotograma por render (FrameRateCap: 30 fps)
        _pending = true;
        var format = output.graphicsFormat;
        if (format == GraphicsFormat.R8G8B8A8_SRGB || format == GraphicsFormat.R8G8B8A8_UNorm)
            command.RequestAsyncReadback(output, OnReadback);
        else
            command.RequestAsyncReadback(output, 0, TextureFormat.RGBA32, OnReadback);
    }

    static void Write(AsyncGPUReadbackRequest request)
    {
        _pending = false;
        if (request.hasError || _view == IntPtr.Zero) return;

        int width = request.width, height = request.height, size = width * height * 4;
        if ((uint)Marshal.ReadInt32(_view) < size) return; // más grande que lo que admite el filtro (4K)
        NativeArray<byte> data = request.GetData<byte>();
        if (_pixels == null || _pixels.Length != size) _pixels = new byte[size];
        data.CopyTo(_pixels);

        uint lockResult = WaitForSingleObject(_mutex, 50);
        if (lockResult != WaitObject0 && lockResult != WaitAbandoned) return; // el lector está ocupado: se salta este
        try
        {
            Marshal.WriteInt32(_view, 4, width);
            Marshal.WriteInt32(_view, 8, height);
            Marshal.WriteInt32(_view, 12, width); // stride en píxeles
            Marshal.WriteInt32(_view, 16, FormatUInt8);
            Marshal.WriteInt32(_view, 20, ResizeLinear); // si la app pide otra resolución, el filtro escala
            Marshal.WriteInt32(_view, 24, MirrorDisabled);
            Marshal.WriteInt32(_view, 28, TimeoutMs);
            Marshal.Copy(_pixels, 0, _view + HeaderSize, size); // filas de arriba abajo, como las quiere el filtro
        }
        finally { ReleaseMutex(_mutex); }
        SetEvent(_sent);
    }

    // Abre los objetos que crea el filtro cuando una aplicación abre la cámara. Hasta entonces
    // falla, y se reintenta cada segundo.
    static bool Open()
    {
        if (_view != IntPtr.Zero) return true;
        if (Time.unscaledTime < _nextTry) return false;
        _nextTry = Time.unscaledTime + RetryInterval;
        if (!_hooked)
        {
            _hooked = true;
            Application.quitting += Close;
        }

        if (_mutex == IntPtr.Zero) _mutex = OpenMutexW(Synchronize, false, MutexName);
        if (_mutex == IntPtr.Zero) return false;
        if (_want == IntPtr.Zero) _want = CreateEventW(IntPtr.Zero, false, false, WantName);
        if (_sent == IntPtr.Zero) _sent = OpenEventW(EventModifyState, false, SentName);
        if (_file == IntPtr.Zero) _file = OpenFileMappingW(FileMapWrite, false, DataName);
        if (_want == IntPtr.Zero || _sent == IntPtr.Zero || _file == IntPtr.Zero) return false;
        _view = MapViewOfFile(_file, FileMapWrite, 0, 0, UIntPtr.Zero);
        return _view != IntPtr.Zero;
    }

    static void Close()
    {
        if (_view != IntPtr.Zero) UnmapViewOfFile(_view);
        foreach (var handle in new[] { _file, _sent, _want, _mutex })
            if (handle != IntPtr.Zero) CloseHandle(handle);
        _view = _file = _sent = _want = _mutex = IntPtr.Zero;
        _pending = false;
        _nextTry = 0f;
    }

    const uint Synchronize = 0x00100000, EventModifyState = 0x0002, FileMapWrite = 0x0002;
    const uint WaitObject0 = 0, WaitAbandoned = 0x80;

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr OpenMutexW(uint access, bool inherit, string name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateEventW(IntPtr attributes, bool manualReset, bool initialState, string name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr OpenEventW(uint access, bool inherit, string name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr OpenFileMappingW(uint access, bool inherit, string name);
    [DllImport("kernel32")] static extern IntPtr MapViewOfFile(IntPtr file, uint access, uint offsetHigh, uint offsetLow, UIntPtr bytes);
    [DllImport("kernel32")] static extern bool UnmapViewOfFile(IntPtr view);
    [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32")] static extern bool ReleaseMutex(IntPtr mutex);
    [DllImport("kernel32")] static extern bool SetEvent(IntPtr handle);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
}
#endif
