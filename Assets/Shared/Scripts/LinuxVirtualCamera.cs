#if UNITY_EDITOR_LINUX || (UNITY_STANDALONE_LINUX && !UNITY_EDITOR)
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cámara virtual de Linux: escribe los fotogramas en un dispositivo v4l2loopback cuyo nombre es
/// "Matte Studio Camera" (lo crea el usuario con Tools/VirtualCamera/Linux/install.sh; el módulo del
/// kernel es suyo, no va con la aplicación). El fotograma va en YUYV, convertido en la GPU
/// (<see cref="YuvPacker"/>), y se le da al dispositivo con write(), sin más copias que la de
/// la lectura de la GPU. Todo con P/Invoke a libc, sin plugin nativo.
///
/// HasConsumer: v4l2loopback 0.13 o más nuevo avisa con un evento cuando una aplicación empieza
/// o deja de leer en streaming (STREAMON/STREAMOFF, lo que hacen Chrome, Firefox, Zoom, OBS…).
/// Con versiones anteriores (Ubuntu 24.04 trae la 0.12.7) se mira cada dos segundos, en otro
/// hilo, si algún otro proceso del usuario tiene abierto el dispositivo (/proc/*/fd).
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
static class LinuxVirtualCamera
{
    const string CardLabel = "Matte Studio Camera";
    const float RetryInterval = 1f, PollInterval = 0.25f, ScanInterval = 2f;

    static int _fd = -1;
    static string _device;
    static int _width, _height; // formato puesto en el dispositivo; 0 si aún no
    static bool _written, _events, _consumer, _hooked;
    const int MaxInFlight = 3; // una lectura tarda ~2 fotogramas en volver: con una sola se queda en 15 fps
    static int _inFlight;
    static float _nextTry, _nextPoll;
    static volatile bool _scanning, _scanFound = true;
    static bool _loggedConsumer = true;
    static byte[] _frame;
    static readonly Action<AsyncGPUReadbackRequest> OnReadback = Write;

    public static bool HasConsumer
    {
        get
        {
            // Hasta escribir el primer fotograma el dispositivo no se anuncia como cámara
            // (exclusive_caps=1) y nadie podría elegirlo: hay que dibujar al menos uno.
            if (_fd < 0 || !_written) return true;
            if (Time.unscaledTime < _nextPoll) return _consumer;
            if (_events)
            {
                _nextPoll = Time.unscaledTime + PollInterval;
                var ev = new V4l2Event();
                while (ioctl(_fd, VidiocDqevent, ref ev) == 0) // el último evento manda
                    if (ev.type == EventClientUsage) _consumer = ev.count != 0;
            }
            else if (!_scanning)
            {
                _nextPoll = Time.unscaledTime + ScanInterval;
                _consumer = _scanFound;
                _scanning = true;
                string device = _device;
                ThreadPool.QueueUserWorkItem(_ => { _scanFound = IsOpenByOthers(device); _scanning = false; });
            }
            if (_consumer != _loggedConsumer)
            {
                _loggedConsumer = _consumer;
                Debug.Log(_consumer ? "Matte Studio Camera: una aplicación está usando la cámara." : "Matte Studio Camera: ninguna aplicación usa la cámara.");
            }
            return _consumer;
        }
    }

    public static void Send(CommandBuffer command, RenderTexture output)
    {
        if (_inFlight >= MaxInFlight || !Open()) return;
        if (!SetFormat(output.width & ~1, output.height)) return;
        RenderTexture packed = YuvPacker.Pack(command, output, uyvy: false);
        if (packed == null) return;
        _inFlight++;
        command.RequestAsyncReadback(packed, OnReadback);
    }

    static void Write(AsyncGPUReadbackRequest request)
    {
        _inFlight = Math.Max(0, _inFlight - 1);
        if (request.hasError || _fd < 0 || request.width * 2 != _width || request.height != _height) return;
        var data = request.GetData<byte>();
        if (_frame == null || _frame.Length != data.Length) _frame = new byte[data.Length];
        data.CopyTo(_frame);
        if ((long)write(_fd, _frame, (IntPtr)_frame.Length) >= 0) { _written = true; return; }
        int error = Marshal.GetLastWin32Error(); // errno
        if (error != EAgain && error != EBusy) Close(); // p. ej. el módulo se quitó: se vuelve a buscar
    }

    // Busca el dispositivo por su nombre en sysfs y lo abre. Si no está, reintenta cada segundo.
    static bool Open()
    {
        if (_fd >= 0) return true;
        if (Time.unscaledTime < _nextTry) return false;
        _nextTry = Time.unscaledTime + RetryInterval;
        if (!_hooked)
        {
            _hooked = true;
            Application.quitting += Close;
        }

        _device = FindDevice();
        if (_device == null) return false;
        _fd = open(_device, ORdWr | ONonBlock); // sin bloqueo: DQEVENT no espera si no hay eventos
        if (_fd < 0)
        {
            Debug.LogWarning($"Matte Studio Camera: no se puede abrir {_device} (errno {Marshal.GetLastWin32Error()}). ¿Permisos del grupo video?");
            return false;
        }
        var subscription = new V4l2EventSubscription { type = EventClientUsage, flags = EventSubFlSendInitial };
        _events = ioctl(_fd, VidiocSubscribeEvent, ref subscription) == 0;
        Debug.Log($"Matte Studio Camera: {_device}" + (_events ? "" : " (v4l2loopback < 0.13: se mira /proc para saber si se usa)"));
        _consumer = false;
        return true;
    }

    static string FindDevice()
    {
        const string sysfs = "/sys/class/video4linux";
        if (!Directory.Exists(sysfs)) return null;
        foreach (string dir in Directory.GetDirectories(sysfs, "video*"))
        {
            try
            {
                if (File.ReadAllText(Path.Combine(dir, "name")).Trim() == CardLabel)
                    return "/dev/" + Path.GetFileName(dir);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    // Sin el evento: ¿algún otro proceso tiene abierto el dispositivo? Solo se pueden mirar los
    // procesos del mismo usuario, que es donde están Teams, Zoom o el navegador.
    static readonly string OwnPid = System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
    static bool IsOpenByOthers(string device)
    {
        var target = new byte[256];
        try
        {
            foreach (string process in Directory.EnumerateDirectories("/proc"))
            {
                string name = Path.GetFileName(process);
                if (name.Length == 0 || !char.IsDigit(name[0]) || name == OwnPid) continue;
                try
                {
                    foreach (string fd in Directory.EnumerateFileSystemEntries(process + "/fd"))
                    {
                        long length = (long)readlink(fd, target, (IntPtr)target.Length);
                        if (length == device.Length && System.Text.Encoding.ASCII.GetString(target, 0, (int)length) == device)
                            return true;
                    }
                }
                catch (Exception) { } // proceso de otro usuario o que ya terminó
            }
        }
        catch (Exception) { return true; } // si no se puede mirar, se dibuja
        return false;
    }

    // YUYV del tamaño de la salida. Solo se cambia cuando cambia el tamaño.
    static bool SetFormat(int width, int height)
    {
        if (width == _width && height == _height) return true;
        var format = new V4l2Format
        {
            type = BufTypeVideoOutput,
            width = (uint)width,
            height = (uint)height,
            pixelformat = PixFmtYuyv,
            field = FieldNone,
            bytesperline = (uint)width * 2,
            sizeimage = (uint)(width * height * 2),
            colorspace = ColorspaceSrgb, // con YUYV: BT.601 de rango limitado, lo que da el shader
        };
        if (ioctl(_fd, VidiocSFmt, ref format) != 0)
        {
            Debug.LogWarning($"Matte Studio Camera: {_device} no acepta YUYV {width}x{height} (errno {Marshal.GetLastWin32Error()}).");
            Close();
            return false;
        }
        _width = width;
        _height = height;
        return true;
    }

    static void Close()
    {
        if (_fd >= 0) close(_fd);
        _fd = -1;
        _width = _height = 0;
        _written = _events = _consumer = false;
        _inFlight = 0;
        _scanFound = true;
        _nextTry = 0f;
    }

    // linux/videodev2.h y v4l2loopback.h (x86_64 y arm64).
    const int ORdWr = 2, ONonBlock = 0x800, EAgain = 11, EBusy = 16;
    const uint BufTypeVideoOutput = 2, FieldNone = 1, ColorspaceSrgb = 8;
    const uint PixFmtYuyv = 'Y' | 'U' << 8 | 'Y' << 16 | 'V' << 24;
    const uint EventClientUsage = 0x08000000 + 0x08E00000 + 1; // V4L2_EVENT_PRI_CLIENT_USAGE
    const uint EventSubFlSendInitial = 1;
    static readonly UIntPtr VidiocSFmt = (UIntPtr)0xC0D05605u;           // _IOWR('V', 5, struct v4l2_format)
    static readonly UIntPtr VidiocSubscribeEvent = (UIntPtr)0x4020565Au; // _IOW('V', 90, struct v4l2_event_subscription)
    static readonly UIntPtr VidiocDqevent = (UIntPtr)0x80885659u;        // _IOR('V', 89, struct v4l2_event)

    // struct v4l2_format con fmt.pix (208 bytes; la unión empieza en el byte 8).
    [StructLayout(LayoutKind.Sequential, Size = 208)]
    struct V4l2Format
    {
        public uint type, _padding;
        public uint width, height, pixelformat, field, bytesperline, sizeimage, colorspace, priv;
        public uint flags, ycbcr_enc, quantization, xfer_func;
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    struct V4l2EventSubscription { public uint type, id, flags; }

    // struct v4l2_event (136 bytes); en el evento de v4l2loopback, u empieza con __u32 count.
    [StructLayout(LayoutKind.Sequential, Size = 136)]
    struct V4l2Event { public uint type, _padding, count; }

    [DllImport("libc", SetLastError = true)] static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)] static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] static extern IntPtr write(int fd, byte[] buffer, IntPtr count);
    [DllImport("libc", SetLastError = true)] static extern IntPtr readlink(string path, byte[] buffer, IntPtr size);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, UIntPtr request, ref V4l2Format format);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, UIntPtr request, ref V4l2EventSubscription subscription);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, UIntPtr request, ref V4l2Event ev);
}
#endif
