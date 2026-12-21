using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// La X de la ventana (y Alt+F4) no cierra Matte Studio: lo minimiza y sigue funcionando en segundo
/// plano, para que la cámara virtual no se quede sin imagen en mitad de una llamada. Se puede
/// cambiar en el menú (<see cref="ControlMenu"/>: "Al cerrar la ventana: Minimizar / Salir"); se
/// guarda en PlayerPrefs. Para salir de verdad: el botón "Salir" del menú (<see cref="Quit"/>) o,
/// en Windows, el icono del área de notificación (clic: mostrar; clic derecho: Mostrar / Salir).
///
/// Solo en el ejecutable; en el Editor la ventana se cierra como siempre.
///
///   Windows   Se engancha a la ventana de Unity (SetWindowSubclass) y solo para el cierre que
///             pide el usuario (WM_SYSCOMMAND SC_CLOSE: la X, Alt+F4, "Cerrar ventana" de la barra de
///             tareas). Un WM_CLOSE suelto (taskkill sin /F, otros programas) cierra Matte Studio, y los
///             avisos de apagar, reiniciar, cerrar sesión o del instalador (Restart Manager) llegan a
///             Unity como siempre.
///   macOS     Application.wantsToQuit: si el cierre viene de la ventana, oculta la aplicación
///             (como Cmd+H; vuelve con su icono del Dock). Si lo pide el sistema o el Dock (un evento
///             de Apple "quit": apagar, cerrar sesión, "Salir" del Dock), sale.
///   Linux     Application.wantsToQuit: minimiza la ventana con X11 (XIconifyWindow). Si no se
///             puede (Wayland sin XWayland), se queda abierta con un aviso de cómo salir.
///   En macOS y Linux solo se para un cierre si la ventana tiene el foco: el que pide el sistema con
///   Matte Studio en segundo plano sale siempre.
/// </summary>
// Solo se usa en el ejecutable, que arranca una vez.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class CloseToBackground
{
    /// <summary>Clave de PlayerPrefs: 1 = la X minimiza (lo normal), 0 = la X cierra Matte Studio.</summary>
    const string PrefKey = "MatteStudio.MinimizeOnClose";

#if !UNITY_EDITOR
    static bool _quitting; // Quit: el cierre que viene ahora no se para
#endif

    /// <summary>Si la X de la ventana minimiza en vez de cerrar.</summary>
    public static bool MinimizeOnClose
    {
        get => PlayerPrefs.GetInt(PrefKey, 1) != 0;
        set
        {
            PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Cierra Matte Studio de verdad (botón "Salir" del menú y del icono de la bandeja).</summary>
    public static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.ExitPlaymode();
#else
        _quitting = true;
        Application.Quit();
#endif
    }

#if !UNITY_EDITOR && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        Application.runInBackground = true; // minimizado sigue mandando imagen a la cámara virtual
#if UNITY_STANDALONE_WIN
        InstallWindows();
#else
        Application.wantsToQuit += WantsToQuit;
#endif
    }
#endif

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    // ---------- Windows ----------

    const uint WmSysCommand = 0x0112, ScClose = 0xF060, WmClose = 0x0010, WmNull = 0x0000;
    const uint WmLButtonUp = 0x0202, WmRButtonUp = 0x0205;
    const uint TrayMessage = 0x8000 + 1; // WM_APP + 1: lo que manda el icono de la bandeja
    const int SwMinimize = 6, SwRestore = 9;
    const uint ShowCommand = 1, QuitCommand = 2;

    static IntPtr _window;
    static uint _taskbarCreated;
    static readonly SubclassProc Proc = WindowProc; // en un campo: el recolector no se lo puede llevar

    static void InstallWindows()
    {
        _window = FindOwnWindow();
        if (_window == IntPtr.Zero || !SetWindowSubclass(_window, Proc, UIntPtr.Zero, UIntPtr.Zero))
        {
            Debug.LogWarning("CloseToBackground: no se encuentra la ventana; la X cerrará Matte Studio.");
            _window = IntPtr.Zero;
            return;
        }
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated"); // el Explorador se ha reiniciado
        Tray(NimAdd);
        Application.quitting += () =>
        {
            Tray(NimDelete);
            RemoveWindowSubclass(_window, Proc, UIntPtr.Zero); // la ventana sobrevive al código C#
        };
    }

    // La ventana del reproductor de Unity de este proceso.
    static IntPtr FindOwnWindow()
    {
        uint process = GetCurrentProcessId();
        for (var window = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "UnityWndClass", null);
             window != IntPtr.Zero;
             window = FindWindowExW(IntPtr.Zero, window, "UnityWndClass", null))
        {
            GetWindowThreadProcessId(window, out uint owner);
            if (owner == process) return window;
        }
        return IntPtr.Zero;
    }

    [AOT.MonoPInvokeCallback(typeof(SubclassProc))]
    static IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        try
        {
            // Los cierres no se pasan a Unity: saldría ahí mismo, con este código C# a medias en la
            // pila, y acabaría con un error. Application.Quit sale al terminar el fotograma.
            bool userClose = message == WmSysCommand && ((uint)wParam.ToInt64() & 0xFFF0) == ScClose;
            if (userClose || message == WmClose)
            {
                if (userClose && MinimizeOnClose && !_quitting) ShowWindow(window, SwMinimize); // y sigue funcionando
                else Application.Quit();
                return IntPtr.Zero;
            }
            // Otra Matte Studio que se ha abierto (con un .matte o sin nada) y se cierra: esta se enseña.
            if (OpenedFiles.Receive(message, lParam))
            {
                Show();
                return (IntPtr)1;
            }
            if (message == TrayMessage)
            {
                uint mouse = (uint)lParam.ToInt64() & 0xFFFF;
                if (mouse == WmLButtonUp) Show();
                else if (mouse == WmRButtonUp) TrayMenu();
                return IntPtr.Zero;
            }
            if (message == _taskbarCreated && _taskbarCreated != 0) Tray(NimAdd);
        }
        catch (Exception e) { Debug.LogException(e); }
        return DefSubclassProc(window, message, wParam, lParam);
    }

    static void Show()
    {
        if (IsIconic(_window)) ShowWindow(_window, SwRestore);
        SetForegroundWindow(_window);
    }

    // Menú del icono: Mostrar / Salir. Mientras está abierto, Unity espera (es un bucle modal).
    static void TrayMenu()
    {
        IntPtr menu = CreatePopupMenu();
        AppendMenuW(menu, 0, (UIntPtr)ShowCommand, UiText.Get("tray.show"));
        AppendMenuW(menu, 0, (UIntPtr)QuitCommand, UiText.Get("tray.quit"));
        GetCursorPos(out var cursor);
        SetForegroundWindow(_window); // si no, el menú no se cierra al pulsar fuera
        uint command = TrackPopupMenuEx(menu, TpmReturnCmd | TpmNoNotify | TpmRightButton, cursor.x, cursor.y, _window, IntPtr.Zero);
        PostMessageW(_window, WmNull, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (command == ShowCommand) Show();
        else if (command == QuitCommand) Quit();
    }

    const uint NimAdd = 0, NimDelete = 2;
    const uint NifMessage = 1, NifIcon = 2, NifTip = 4;
    const uint TpmRightButton = 0x0002, TpmNoNotify = 0x0080, TpmReturnCmd = 0x0100;

    // Pone o quita el icono del área de notificación, con el icono del ejecutable.
    static void Tray(uint action)
    {
        var icon = new NotifyIconData
        {
            size = (uint)Marshal.SizeOf<NotifyIconData>(),
            window = _window,
            id = 1,
            flags = NifMessage | NifIcon | NifTip,
            callbackMessage = TrayMessage,
            tip = "Matte Studio",
        };
        if (action == NimAdd)
        {
            string data = Application.dataPath; // <carpeta>/MatteStudio_Data, junto a MatteStudio.exe
            ExtractIconExW(data.Substring(0, data.Length - "_Data".Length) + ".exe", 0, IntPtr.Zero, out icon.icon, 1);
            if (icon.icon == IntPtr.Zero) icon.icon = LoadIconW(IntPtr.Zero, (IntPtr)32512); // IDI_APPLICATION
        }
        Shell_NotifyIconW(action, ref icon);
    }

    delegate IntPtr SubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int x, y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyIconData
    {
        public uint size;
        public IntPtr window;
        public uint id, flags, callbackMessage;
        public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip;
        public uint state, stateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
        public uint versionOrTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string infoTitle;
        public uint infoFlags;
        public Guid guid;
        public IntPtr balloonIcon;
    }

    [DllImport("comctl32")] static extern bool SetWindowSubclass(IntPtr window, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32")] static extern bool RemoveWindowSubclass(IntPtr window, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32")] static extern IntPtr DefSubclassProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string title);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32")] static extern uint GetCurrentProcessId();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32")] static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr menu, uint flags, UIntPtr id, string text);
    [DllImport("user32")] static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr window, IntPtr parameters);
    [DllImport("user32")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32")] static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint action, ref NotifyIconData data);

#elif (UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX) && !UNITY_EDITOR
    // ---------- macOS y Linux ----------

    static bool WantsToQuit()
    {
        if (_quitting || !MinimizeOnClose || !Application.isFocused || AskedBySystem()) return true;
        if (!Minimize()) ControlMenu.Toast(UiText.Get("toast.still_running"));
        return false;
    }

#if UNITY_STANDALONE_OSX
    const string ObjC = "/usr/lib/libobjc.dylib";

    // Un evento de Apple "quit" en curso: lo manda el sistema (apagar, reiniciar, cerrar sesión) o
    // el Dock. Cerrar la ventana o Cmd+Q no lo traen (Cmd+Q se mira con las teclas pulsadas).
    static bool AskedBySystem()
    {
        try
        {
            // Cmd+Q es "salir" en macOS: sale de verdad. Solo la ventana (botón rojo, Cmd+W) minimiza.
            const ulong CommandKey = 1UL << 20; // NSEventModifierFlagCommand
            ulong flags = (ulong)objc_msgSend(objc_getClass("NSEvent"), sel_registerName("modifierFlags")).ToInt64();
            if ((flags & CommandKey) != 0 && UnityEngine.InputSystem.Keyboard.current is { qKey: { isPressed: true } }) return true;
            IntPtr manager = objc_msgSend(objc_getClass("NSAppleEventManager"), sel_registerName("sharedAppleEventManager"));
            return objc_msgSend(manager, sel_registerName("currentAppleEvent")) != IntPtr.Zero;
        }
        catch (Exception) { return true; }
    }

    // Como Cmd+H: la aplicación se oculta y vuelve al pulsar su icono del Dock.
    static bool Minimize()
    {
        try
        {
            IntPtr app = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            objc_msgSend(app, sel_registerName("hide:"), IntPtr.Zero);
            return true;
        }
        catch (Exception) { return false; }
    }

    [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC)] static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC)] static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr argument);
#else
    const string X11 = "libX11.so.6";

    static bool AskedBySystem() => false; // la ventana sin foco ya basta (ver WantsToQuit)

    // Minimiza la ventana con el foco, que es la nuestra (WantsToQuit lo ha comprobado).
    static bool Minimize()
    {
        try
        {
            IntPtr display = XOpenDisplay(null);
            if (display == IntPtr.Zero) return false;
            XGetInputFocus(display, out IntPtr window, out _);
            bool done = window.ToInt64() > 1 && XIconifyWindow(display, window, XDefaultScreen(display)) != 0; // 0 = None, 1 = PointerRoot
            XCloseDisplay(display);
            return done;
        }
        catch (Exception) { return false; }
    }

    [DllImport(X11)] static extern IntPtr XOpenDisplay(string name);
    [DllImport(X11)] static extern int XCloseDisplay(IntPtr display);
    [DllImport(X11)] static extern int XDefaultScreen(IntPtr display);
    [DllImport(X11)] static extern int XGetInputFocus(IntPtr display, out IntPtr window, out int revertTo);
    [DllImport(X11)] static extern int XIconifyWindow(IntPtr display, IntPtr window, int screen);
#endif
#endif
}
