using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Debug = UnityEngine.Debug;

/// <summary>
/// Diálogos del sistema para elegir dónde guardar o qué abrir, sin parar el programa: el diálogo va en otro
/// hilo o en otro proceso, así la cámara virtual sigue enviando imagen mientras está abierto.
///   Windows  GetSaveFileName / GetOpenFileName (comdlg32) en un hilo propio
///   macOS    osascript (choose file name / choose file)
///   Linux    zenity y, si no está, kdialog
/// Devuelve la ruta elegida o null si se cancela. Si no hay ningún diálogo disponible, lanza
/// <see cref="NotSupportedException"/>.
/// </summary>
public static class FileDialog
{
    public static Task<string> Save(string title, string folder, string fileName, string extension, string filterName)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        return OnThread(() => Windows(title, folder, fileName, extension, filterName, save: true));
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        return Run("osascript", new[] { "-e", $"POSIX path of (choose file name with prompt {AppleText(title)} default name {AppleText(fileName)} default location (POSIX file {AppleText(folder)}))" })
            .ContinueWith(t => WithExtension(t.Result, extension));
#else
        return Linux(title, Path.Combine(folder, fileName), extension, filterName, save: true)
            .ContinueWith(t => WithExtension(t.Result, extension));
#endif
    }

    public static Task<string> Open(string title, string folder, string extension, string filterName)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        return OnThread(() => Windows(title, folder, null, extension, filterName, save: false));
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        return Run("osascript", new[] { "-e", $"POSIX path of (choose file with prompt {AppleText(title)} default location (POSIX file {AppleText(folder)}))" });
#else
        return Linux(title, folder + Path.DirectorySeparatorChar, extension, filterName, save: false);
#endif
    }

    // Guardando, que el archivo acabe en la extensión aunque se escriba el nombre sin ella.
    static string WithExtension(string path, string extension) =>
        path == null || path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? path : path + extension;

    // ---------- Windows ----------

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    static Task<string> OnThread(Func<string> dialog)
    {
        var owner = GetActiveWindow(); // la ventana del programa: el diálogo va delante de ella
        var result = new TaskCompletionSource<string>();
        var thread = new Thread(() =>
        {
            // El diálogo necesita un hilo STA (las extensiones del explorador usan COM).
            CoInitializeEx(IntPtr.Zero, 0x2);
            try
            {
                _owner = owner;
                result.SetResult(dialog());
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
            finally
            {
                CoUninitialize();
            }
        }) { IsBackground = true, Name = "File dialog" };
        thread.Start();
        return result.Task;
    }

    [ThreadStatic] static IntPtr _owner;

    static string Windows(string title, string folder, string fileName, string extension, string filterName, bool save)
    {
        const int MaxPath = 32768;
        var buffer = Marshal.AllocHGlobal(MaxPath * 2);
        try
        {
            // El nombre propuesto va en el mismo búfer donde vuelve la ruta elegida.
            var initial = (fileName ?? "") + '\0';
            Marshal.Copy(initial.ToCharArray(), 0, buffer, Math.Min(initial.Length, MaxPath));
            var dialog = new OpenFileName
            {
                structSize = Marshal.SizeOf<OpenFileName>(),
                owner = _owner,
                filter = $"{filterName} (*{extension})\0*{extension}\0\0",
                file = buffer,
                maxFile = MaxPath,
                initialDir = folder,
                title = title,
                defExt = extension.TrimStart('.'),
                // Explorer, sin cambiar la carpeta de trabajo, ruta y archivo que existan / preguntar si se pisa.
                flags = 0x00080000 | 0x00000008 | (save ? 0x00000002 | 0x00000800 : 0x00001000 | 0x00000800),
            };
            bool ok = save ? GetSaveFileNameW(ref dialog) : GetOpenFileNameW(ref dialog);
            if (!ok)
            {
                uint error = CommDlgExtendedError();
                if (error != 0) Debug.LogWarning($"FileDialog: error {error:X}");
                return null;
            }
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFileName
    {
        public int structSize;
        public IntPtr owner;
        public IntPtr instance;
        public string filter;
        public IntPtr customFilter;
        public int maxCustomFilter;
        public int filterIndex;
        public IntPtr file;
        public int maxFile;
        public IntPtr fileTitle;
        public int maxFileTitle;
        public string initialDir;
        public string title;
        public int flags;
        public short fileOffset;
        public short fileExtension;
        public string defExt;
        public IntPtr customData;
        public IntPtr hook;
        public IntPtr templateName;
        public IntPtr reserved;
        public int reserved2;
        public int flagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetSaveFileNameW(ref OpenFileName dialog);

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetOpenFileNameW(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    static extern uint CommDlgExtendedError();

    [DllImport("user32.dll")]
    static extern IntPtr GetActiveWindow();

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr reserved, uint flags);

    [DllImport("ole32.dll")]
    static extern void CoUninitialize();
#endif

    // ---------- macOS y Linux: otro programa ----------

#if !(UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
#if !(UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX)
    static async Task<string> Linux(string title, string start, string extension, string filterName, bool save)
    {
        try
        {
            var arguments = new System.Collections.Generic.List<string>
                { "--file-selection", "--title", title, "--filename", start, "--file-filter", $"{filterName} | *{extension}" };
            if (save) arguments.AddRange(new[] { "--save", "--confirm-overwrite" });
            return await Run("zenity", arguments.ToArray());
        }
        catch (NotSupportedException)
        {
            var mode = save ? "--getsavefilename" : "--getopenfilename";
            return await Run("kdialog", new[] { "--title", title, mode, start, $"*{extension}|{filterName}" });
        }
    }
#endif

    // Un argumento entre comillas, tal como lo separa Mono (las comillas y barras de dentro, escapadas).
    static string Quote(string argument) => "\"" + argument.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    static string AppleText(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    // Lanza el programa sin consola y devuelve lo que escriba (la ruta), o null si se cancela.
    static Task<string> Run(string program, string[] arguments)
    {
        var start = new ProcessStartInfo(program, string.Join(" ", Array.ConvertAll(arguments, Quote)))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        Process process;
        try
        {
            process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new NotSupportedException($"'{program}' no está instalado");
        }
        if (process == null) throw new NotSupportedException($"'{program}' no se pudo abrir");
        return Task.Run(() =>
        {
            using (process)
            {
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                var path = output.Trim();
                return process.ExitCode == 0 && path.Length > 0 ? path : null;
            }
        });
    }
#endif
}
