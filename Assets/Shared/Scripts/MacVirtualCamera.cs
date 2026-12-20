#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cámara virtual de macOS: la "Matte Studio Camera" es una Camera Extension de CoreMediaIO
/// (Tools/VirtualCamera/macOS, macOS 12.3+), que se activa una vez con la app "Matte Studio Camera".
/// La extensión tiene un stream de entrada (sink) por el que Unity le da los fotogramas; lo hace
/// el plugin nativo MatteStudioCamera.bundle (Tools/VirtualCamera/macOS/Plugin), que en las
/// releases va dentro de MatteStudio.app/Contents/PlugIns. El fotograma va en UYVY ('2vuy'),
/// convertido en la GPU (<see cref="YuvPacker"/>).
///
/// HasConsumer: la extensión publica cuántas aplicaciones están leyendo la cámara y el plugin
/// lo consulta (como mucho cuatro veces por segundo).
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
static class MacVirtualCamera
{
    const float RetryInterval = 1f, PollInterval = 0.25f;

    static bool _connected, _hooked, _missing, _consumer = true;
    const int MaxInFlight = 3; // una lectura tarda ~2 fotogramas en volver: con una sola se queda en 15 fps
    static int _inFlight;
    static float _nextTry, _nextPoll;
    static byte[] _frame;
    static readonly Action<AsyncGPUReadbackRequest> OnReadback = Write;

    public static bool HasConsumer
    {
        get
        {
            if (!_connected) return true; // sin la extensión no se sabe: se dibuja
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + PollInterval;
                int clients = MatteStudioCamera_Clients();
                _consumer = clients != 0; // -1: no se sabe
            }
            return _consumer;
        }
    }

    public static void Send(CommandBuffer command, RenderTexture output)
    {
        if (_inFlight >= MaxInFlight || !Open()) return;
        RenderTexture packed = YuvPacker.Pack(command, output, uyvy: true);
        if (packed == null) return;
        _inFlight++;
        command.RequestAsyncReadback(packed, OnReadback);
    }

    static void Write(AsyncGPUReadbackRequest request)
    {
        _inFlight = Math.Max(0, _inFlight - 1);
        if (request.hasError || !_connected) return;
        var data = request.GetData<byte>();
        if (_frame == null || _frame.Length != data.Length) _frame = new byte[data.Length];
        data.CopyTo(_frame);
        int width = request.width * 2, height = request.height;
        if (!MatteStudioCamera_Send(_frame, width, height, width * 2)) Close(); // la extensión se fue: se vuelve a buscar
    }

    // Se conecta al stream de entrada de la extensión. Si no está instalada, reintenta cada segundo.
    static bool Open()
    {
        if (_connected) return true;
        if (_missing || Time.unscaledTime < _nextTry) return false;
        _nextTry = Time.unscaledTime + RetryInterval;
        if (!_hooked)
        {
            _hooked = true;
            Application.quitting += Close;
        }
        try { _connected = MatteStudioCamera_Open("Matte Studio Camera"); }
        catch (DllNotFoundException)
        {
            // En el Editor no está el plugin a menos que se compile (Tools/VirtualCamera/macOS/build.sh).
            _missing = true;
            Debug.LogWarning("Matte Studio Camera: falta el plugin MatteStudioCamera.bundle; no se envía imagen a la cámara.");
        }
        return _connected;
    }

    static void Close()
    {
        if (_connected) MatteStudioCamera_Close();
        _connected = false;
        _inFlight = 0;
        _consumer = true;
        _nextTry = 0f;
    }

    const string Plugin = "MatteStudioCamera";
    [DllImport(Plugin)] [return: MarshalAs(UnmanagedType.I1)] static extern bool MatteStudioCamera_Open(string deviceName);
    [DllImport(Plugin)] [return: MarshalAs(UnmanagedType.I1)] static extern bool MatteStudioCamera_Send(byte[] uyvy, int width, int height, int bytesPerRow);
    [DllImport(Plugin)] static extern int MatteStudioCamera_Clients();
    [DllImport(Plugin)] static extern void MatteStudioCamera_Close();
}
#endif
