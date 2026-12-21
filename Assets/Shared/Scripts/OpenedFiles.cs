using System;
using System.Collections.Concurrent;
using System.IO;
using UnityEngine;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
#endif

/// <summary>
/// Los .matte que se abren con Matte Studio desde fuera: doble clic (el instalador asocia la extensión), "Abrir con"
/// o arrastrarlos sobre el ejecutable. Y que solo haya una Matte Studio abierta.
///   - Al arrancar, un .matte en la línea de órdenes queda pendiente.
///   - Windows: la primera instancia crea un mutex con nombre. Si ya existía, hay otra abierta: esta le pasa su .matte
///     (o nada, solo para que se enseñe) con WM_COPYDATA a su ventana, que lo recibe en CloseToBackground, y se
///     termina enseguida. Por eso "Force Single Instance" está desactivado en Player Settings: Unity cerraría la
///     segunda sin pasar el archivo a la primera.
///   - SceneSwitcher abre el editor de escenas cuando hay uno pendiente, y el editor lo importa igual que "Importar"
///     (SceneEditorController.Files.cs): una escena nueva de "Mis escenas", comprobada con el catálogo y, si viene
///     firmada, con la firma del Workshop.
/// </summary>
public static class OpenedFiles
{
    static readonly ConcurrentQueue<string> Pending = new();

    /// <summary>Hay algún .matte esperando a que el editor lo importe.</summary>
    public static bool Any => !Pending.IsEmpty;

    public static bool TryTake(out string path) => Pending.TryDequeue(out path);

    /// <summary>Un archivo abierto desde fuera. Lo que no es un .matte que exista se ignora.</summary>
    public static void Add(string path)
    {
        path = path?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path) || !path.EndsWith(MattePackage.Extension, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            path = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return;
        }
        if (File.Exists(path)) Pending.Enqueue(path);
    }

    static string FromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 1; i < args.Length; i++)
            if (args[i].EndsWith(MattePackage.Extension, StringComparison.OrdinalIgnoreCase)) return args[i];
        return null;
    }

#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
    // Lo antes posible: si hay otra abierta, esta se cierra antes de cargar nada (ni la cámara virtual).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Startup()
    {
        string file = FromCommandLine();
#if UNITY_STANDALONE_WIN
        if (HandOver(file)) return;
#endif
        if (file != null) Add(file);
    }
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    // ---------- Windows: una sola instancia ----------

    const string MutexName = "Local\\MatteStudio.SingleInstance";
    const uint WmCopyData = 0x004A;
    static readonly UIntPtr CopyDataTag = (UIntPtr)0x4D415454u; // "MATT": para no confundirlo con otros WM_COPYDATA
    const int ErrorAlreadyExists = 183;
    const uint SmtoAbortIfHung = 0x0002;
    const int MaxPathBytes = 64 * 1024;

    static IntPtr _mutex; // se queda abierto mientras viva el proceso: así se sabe que hay una Matte Studio

    // True si ya había otra Matte Studio: se le pasa el archivo y este proceso se termina (no vuelve de aquí).
    static bool HandOver(string file)
    {
        _mutex = CreateMutexW(IntPtr.Zero, false, MutexName);
        if (_mutex == IntPtr.Zero || Marshal.GetLastWin32Error() != ErrorAlreadyExists) return false;

        // La otra puede estar arrancando: hasta que no engancha su ventana (CloseToBackground) no contesta, así que
        // se reintenta unos segundos. Si no contesta, el archivo se pierde, pero no se abren dos.
        string text = file != null && File.Exists(file.Trim('"')) ? Path.GetFullPath(file.Trim('"')) : "";
        for (int i = 0; i < 50; i++)
        {
            IntPtr window = OtherWindow();
            if (window != IntPtr.Zero)
            {
                GetWindowThreadProcessId(window, out uint other);
                AllowSetForegroundWindow(other); // que pueda ponerse delante: el doble clic se lo da a esta
                if (Send(window, text)) break;
            }
            Thread.Sleep(200);
        }
        TerminateProcess(GetCurrentProcess(), 0);
        return true;
    }

    // La ventana de la otra Matte Studio: una de Unity con este mismo título, de otro proceso.
    static IntPtr OtherWindow()
    {
        uint self = GetCurrentProcessId();
        var title = new StringBuilder(256);
        for (var window = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "UnityWndClass", null);
             window != IntPtr.Zero;
             window = FindWindowExW(IntPtr.Zero, window, "UnityWndClass", null))
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner == self) continue;
            title.Clear();
            GetWindowTextW(window, title, title.Capacity);
            if (title.ToString() == Application.productName) return window;
        }
        return IntPtr.Zero;
    }

    static bool Send(IntPtr window, string text)
    {
        IntPtr buffer = Marshal.StringToHGlobalUni(text);
        try
        {
            var data = new CopyData { dwData = CopyDataTag, cbData = (text.Length + 1) * 2, lpData = buffer };
            return SendMessageTimeoutW(window, WmCopyData, IntPtr.Zero, ref data, SmtoAbortIfHung, 5000, out var result) != IntPtr.Zero
                   && result == (IntPtr)1;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Lo llama el procedimiento de la ventana (CloseToBackground) con cada mensaje. True si era el WM_COPYDATA de
    /// otra Matte Studio: su archivo (si trae) queda pendiente, y hay que contestar 1 y enseñar la ventana.
    /// </summary>
    public static bool Receive(uint message, IntPtr lParam)
    {
        if (message != WmCopyData || lParam == IntPtr.Zero) return false;
        var data = Marshal.PtrToStructure<CopyData>(lParam);
        if (data.dwData != CopyDataTag) return false;
        if (data.lpData != IntPtr.Zero && data.cbData >= 4 && data.cbData <= MaxPathBytes)
            Add(Marshal.PtrToStringUni(data.lpData, data.cbData / 2 - 1)); // sin el 0 del final
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CopyData
    {
        public UIntPtr dwData;
        public int cbData;
        public IntPtr lpData;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateMutexW(IntPtr attributes, bool initialOwner, string name);

    [DllImport("kernel32")] static extern uint GetCurrentProcessId();
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr process, uint exitCode);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string title);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr window, StringBuilder text, int capacity);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(uint process);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr wParam, ref CopyData lParam, uint flags, uint timeout, out IntPtr result);
#endif
}
