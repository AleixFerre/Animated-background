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
///   - También un enlace mattestudio://open?url=… (el instalador registra el esquema): "Abrir en Matte Studio" del panel
///     de administración de la web. La url solo puede ser un enlace de vista previa de nuestra API
///     (<see cref="MatteStudioApi.BaseUrl"/>/preview/…); se baja (<see cref="DownloadLinks"/>) y sigue como un archivo.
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
    /// <summary>El esquema de los enlaces que abren Matte Studio (registrado por el instalador).</summary>
    public const string LinkScheme = "mattestudio";

    static readonly ConcurrentQueue<string> Pending = new();
    static readonly ConcurrentQueue<string> Previews = new(); // tickets de /preview/ por bajar
    static bool _downloading;

    /// <summary>Hay algún .matte esperando a que el editor lo importe.</summary>
    public static bool Any => !Pending.IsEmpty;

    public static bool TryTake(out string path) => Pending.TryDequeue(out path);

    /// <summary>Un archivo o enlace abierto desde fuera. Lo que no es un .matte que exista ni un enlace válido se ignora.</summary>
    public static void Add(string path)
    {
        path = path?.Trim().Trim('"');
        if (string.IsNullOrEmpty(path)) return;
        if (path.StartsWith(LinkScheme + ":", StringComparison.OrdinalIgnoreCase))
        {
            string ticket = PreviewTicket(path);
            if (ticket != null) Previews.Enqueue(ticket);
            else Debug.LogWarning("OpenedFiles: un enlace mattestudio: que no es de vista previa de la API; se ignora.");
            return;
        }
        if (!path.EndsWith(MattePackage.Extension, StringComparison.OrdinalIgnoreCase)) return;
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

    /// <summary>
    /// El ticket de un enlace mattestudio://open?url=&lt;API&gt;/preview/&lt;ticket&gt;, o null si no es exactamente eso. La
    /// url tiene que ser de <see cref="MatteStudioApi.BaseUrl"/>: un enlace no puede hacer que se baje nada de otro sitio.
    /// </summary>
    public static string PreviewTicket(string link)
    {
        if (link == null || link.Length > 4096) return null;
        string rest = null;
        foreach (var start in new[] { LinkScheme + "://open?url=", LinkScheme + "://open/?url=" })
            if (link.StartsWith(start, StringComparison.OrdinalIgnoreCase)) rest = link.Substring(start.Length);
        if (rest == null || rest.Contains("&")) return null;
        string url;
        try
        {
            url = Uri.UnescapeDataString(rest);
        }
        catch (UriFormatException)
        {
            return null;
        }
        string prefix = MatteStudioApi.BaseUrl + "/preview/";
        if (!url.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string ticket = url.Substring(prefix.Length);
        if (ticket.Length == 0 || ticket.Length > 2048) return null;
        foreach (char c in ticket)
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or '.')) return null;
        return ticket;
    }

    /// <summary>
    /// Baja los enlaces de vista previa pendientes, de uno en uno, a la carpeta temporal y los deja como archivos
    /// pendientes. Lo llama SceneSwitcher cada fotograma (UnityWebRequest va en el hilo principal).
    /// </summary>
    public static async void DownloadLinks()
    {
        if (_downloading || !Previews.TryDequeue(out var ticket)) return;
        _downloading = true;
        try
        {
            var data = await MatteStudioApi.Client.DownloadPreview(ticket);
            string folder = Path.Combine(Application.temporaryCachePath, "Opened");
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.GetFiles(folder, "*" + MattePackage.Extension))
                if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old);
            string path = Path.Combine(folder, $"preview-{DateTime.UtcNow:yyyyMMddHHmmssfff}{MattePackage.Extension}");
            File.WriteAllBytes(path, data);
            Pending.Enqueue(path);
        }
        catch (Exception e)
        {
            // Sin el enlace en el registro: vale para bajar esa escena unos minutos.
            Debug.LogWarning($"OpenedFiles: no se pudo bajar la vista previa ({e.GetType().Name}: {e.Message})");
            ControlMenu.Toast(UiText.Get("open.preview_failed"));
        }
        finally
        {
            _downloading = false;
        }
    }

    static string FromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 1; i < args.Length; i++)
            if (args[i].EndsWith(MattePackage.Extension, StringComparison.OrdinalIgnoreCase) ||
                args[i].StartsWith(LinkScheme + ":", StringComparison.OrdinalIgnoreCase))
                return args[i];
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
    const int MaxTextBytes = 64 * 1024; // una ruta o un enlace, en UTF-16

    static IntPtr _mutex; // se queda abierto mientras viva el proceso: así se sabe que hay una Matte Studio

    // True si ya había otra Matte Studio: se le pasa el archivo y este proceso se termina (no vuelve de aquí).
    static bool HandOver(string file)
    {
        _mutex = CreateMutexW(IntPtr.Zero, false, MutexName);
        if (_mutex == IntPtr.Zero || Marshal.GetLastWin32Error() != ErrorAlreadyExists) return false;

        // La otra puede estar arrancando: hasta que no engancha su ventana (CloseToBackground) no contesta, así que
        // se reintenta unos segundos. Si no contesta, el archivo se pierde, pero no se abren dos.
        string text = file == null ? ""
            : file.StartsWith(LinkScheme + ":", StringComparison.OrdinalIgnoreCase) ? file
            : File.Exists(file.Trim('"')) ? Path.GetFullPath(file.Trim('"')) : "";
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
        if (data.lpData != IntPtr.Zero && data.cbData >= 4 && data.cbData <= MaxTextBytes)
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
