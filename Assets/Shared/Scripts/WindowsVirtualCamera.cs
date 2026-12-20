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
/// Lo llama <see cref="VirtualCamera"/> tras cada fotograma. Solo se lee la imagen de la GPU y se
/// entrega mientras alguna aplicación tiene la cámara en marcha (<see cref="HasConsumer"/>); si no,
/// <see cref="IdleMode"/> deja de dibujar.
/// </summary>
// El estado son handles del sistema: se cierran al salir (Application.quitting).
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
static class WindowsVirtualCamera
{
    // Mismo protocolo que Source/shared.inl de Unity Capture. Dispositivo 1 ("Matte Studio Camera"):
    // nombres sin número. Para pruebas, -vcam-device N usa el dispositivo N (nombres acabados en N-1).
    static readonly string Suffix = DeviceSuffix();
    static readonly string MutexName = "UnityCapture_Mutx" + Suffix, WantName = "UnityCapture_Want" + Suffix;
    static readonly string SentName = "UnityCapture_Sent" + Suffix, DataName = "UnityCapture_Data" + Suffix;
    const int HeaderSize = 32; // maxSize, width, height, stride, format, resizemode, mirrormode, timeout
    const int FormatUInt8 = 0, ResizeLinear = 1, MirrorDisabled = 0;
    const int TimeoutMs = 1000; // pasado este tiempo sin fotogramas, el filtro avisa de que Unity paró
    const float RetryInterval = 0.2f;
    const float ConsumerGrace = 2f; // sin peticiones del filtro durante este tiempo: ya no hay nadie

    static IntPtr _mutex, _want, _sent, _file, _view;
    static float _nextTry, _lastRequest = float.NegativeInfinity;
    static int _polledFrame = -1;
    const int MaxInFlight = 3; // una lectura tarda ~2 fotogramas en volver: con una sola se quedaba en 15 fps
    static int _inFlight;
    static bool _hooked, _hasConsumer;
    static byte[] _pixels;
    static readonly Action<AsyncGPUReadbackRequest> OnReadback = Write;

    /// <summary>
    /// Alguna aplicación (Teams, Zoom, Meet, OBS...) tiene la cámara virtual en marcha y pide imagen.
    /// Se mira una vez por fotograma.
    /// </summary>
    public static bool HasConsumer
    {
        get
        {
            if (_polledFrame == Time.frameCount) return _hasConsumer;
            _polledFrame = Time.frameCount;
            bool had = _hasConsumer;
            _hasConsumer = WindowsHasConsumer();
            if (had && !_hasConsumer) ShowIdleScreen();
            return _hasConsumer;
        }
    }

    public static void Send(CommandBuffer command, RenderTexture output)
    {
        if (_inFlight >= MaxInFlight || !HasConsumer || !Open()) return; // un fotograma por render (FrameRateCap: 30 fps)
        _inFlight++;
        var format = output.graphicsFormat;
        if (format == GraphicsFormat.R8G8B8A8_SRGB || format == GraphicsFormat.R8G8B8A8_UNorm)
            command.RequestAsyncReadback(output, OnReadback);
        else
            command.RequestAsyncReadback(output, 0, TextureFormat.RGBA32, OnReadback);
    }

    static void Write(AsyncGPUReadbackRequest request)
    {
        _inFlight = Math.Max(0, _inFlight - 1);
        if (request.hasError || _view == IntPtr.Zero || !_hasConsumer) return; // ya no hay nadie: no se deja imagen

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

    // ---------- Windows: ¿alguien usa la cámara? ----------
    // El filtro, mientras una aplicación tiene la cámara en marcha, pide un fotograma (evento Want)
    // cada vez que entrega uno: unas 30 veces por segundo, y al menos 5 si Unity no manda nada (espera
    // 200 ms a cada uno). Con la aplicación cerrada o la cámara parada no pide nada, aunque la
    // memoria compartida siga existiendo (la mantiene abierta Unity, o la aplicación sin cerrar la cámara).
    // Solo se espera Want aquí: el filtro nunca lo espera, así que no se le quita nada a nadie.
    static bool WindowsHasConsumer()
    {
        float now = Time.realtimeSinceStartup;
        Hook();
        // Want lo crea Unity: sin él el filtro no termina de abrir la memoria compartida.
        if (_want == IntPtr.Zero) _want = CreateEventW(IntPtr.Zero, false, false, WantName);
        if (_want != IntPtr.Zero && WaitForSingleObject(_want, 0) == WaitObject0) _lastRequest = now;
        // Memoria recién creada: el filtro no pide nada hasta recibir el primer fotograma (ancho 0),
        // así que se le manda.
        else if (Open() && Marshal.ReadInt32(_view, 4) == 0) _lastRequest = now;
        return now - _lastRequest < ConsumerGrace;
    }

    // Al quedarse sin nadie: si otra aplicación abre luego la cámara, el filtro enseña su pantalla
    // de espera mientras Unity vuelve a arrancar, no el último fotograma de la llamada anterior.
    // Se quita el aviso del último envío (Sent), que nadie recogió, y con timeout 1 ms al filtro le
    // basta un fotograma sin imagen nueva para enseñar la espera; el siguiente envío lo vuelve a poner.
    static void ShowIdleScreen()
    {
        if (_view == IntPtr.Zero) return;
        uint lockResult = WaitForSingleObject(_mutex, 50);
        if (lockResult != WaitObject0 && lockResult != WaitAbandoned) return;
        Marshal.WriteInt32(_view, 28, 1);
        ResetEvent(_sent);
        ReleaseMutex(_mutex);
    }

    static string DeviceSuffix()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-vcam-device" && int.TryParse(args[i + 1], out int device) && device > 1)
                return ((char)('0' + device - 1)).ToString();
        return "";
    }

    static void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        Application.quitting += Close;
    }

    // Abre los objetos que crea el filtro cuando una aplicación pone en marcha la cámara. Hasta entonces
    // falla, y se reintenta cada 0,2 s.
    static bool Open()
    {
        if (_view != IntPtr.Zero) return true;
        if (Time.unscaledTime < _nextTry) return false;
        _nextTry = Time.unscaledTime + RetryInterval;
        Hook();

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
        _hasConsumer = false;
        _inFlight = 0;
        _nextTry = 0f;
        _lastRequest = float.NegativeInfinity;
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
    [DllImport("kernel32")] static extern bool ResetEvent(IntPtr handle);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
}
#endif
