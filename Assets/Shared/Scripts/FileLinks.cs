#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Que los .matte y los enlaces mattestudio:// abran Matte Studio también sin el instalador: la versión portable y la
/// de itch.io (que es la portable). El instalador lo registra para todo el equipo (HKLM, ver installer/MatteStudio.iss);
/// sin él, la app lo registra para este usuario (HKCU, sin pedir permisos) al arrancar, apuntando a este ejecutable.
///   - Si el registro del instalador existe y su ejecutable también, no se escribe nada, y se quita lo que una copia
///     portable hubiera dejado en HKCU: si no, HKCU taparía al instalado.
///   - Solo se escribe lo que no está ya así (la primera vez, o si el ejecutable se ha movido), y entonces se avisa al
///     Explorador. La extensión .matte solo se toma si no la tenía otro programa.
/// Lo que se abre así lo recibe <see cref="OpenedFiles"/>.
/// </summary>
public static class FileLinks
{
    const string ProgId = "MatteStudio.Scene";
    const string Classes = "Software\\Classes\\";
    static readonly IntPtr HkeyCurrentUser = (IntPtr)unchecked((int)0x80000001);
    static readonly IntPtr HkeyLocalMachine = (IntPtr)unchecked((int)0x80000002);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Register()
    {
        string exe = OwnExecutable();
        if (exe == null) return;
        // En otro hilo: son unas lecturas del registro, pero que no retrasen el primer fotograma.
        Task.Run(() =>
        {
            try
            {
                Apply(exe);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"FileLinks: no se pudo registrar .matte y mattestudio:// ({e.GetType().Name}: {e.Message})");
            }
        });
    }

    static void Apply(string exe)
    {
        string command = $"\"{exe}\" \"%1\"";
        if (Installed(Classes + ProgId + "\\shell\\open\\command") && Installed(Classes + OpenedFiles.LinkScheme + "\\shell\\open\\command"))
        {
            // Instalado: lo de una copia portable en HKCU taparía al del instalador.
            bool removed = RegDeleteTreeW(HkeyCurrentUser, Classes + ProgId) == 0;
            removed |= RegDeleteTreeW(HkeyCurrentUser, Classes + OpenedFiles.LinkScheme) == 0;
            if (removed) Notify();
            return;
        }

        bool changed = false;
        string extension = Classes + MattePackage.Extension;
        string current = Read(HkeyCurrentUser, extension, null);
        if (string.IsNullOrEmpty(current) && string.IsNullOrEmpty(Read(HkeyLocalMachine, extension, null)))
            changed |= Write(extension, null, ProgId);
        changed |= Write(extension + "\\OpenWithProgids", ProgId, "");
        changed |= Write(Classes + ProgId, null, "Matte Studio scene");
        changed |= Write(Classes + ProgId + "\\DefaultIcon", null, exe + ",0");
        changed |= Write(Classes + ProgId + "\\shell\\open\\command", null, command);
        changed |= Write(Classes + OpenedFiles.LinkScheme, null, "URL:Matte Studio");
        changed |= Write(Classes + OpenedFiles.LinkScheme, "URL Protocol", "");
        changed |= Write(Classes + OpenedFiles.LinkScheme + "\\DefaultIcon", null, exe + ",0");
        changed |= Write(Classes + OpenedFiles.LinkScheme + "\\shell\\open\\command", null, command);
        if (changed)
        {
            Notify();
            Debug.Log("FileLinks: .matte y mattestudio:// registrados para este usuario.");
        }
    }

    // El instalador lo registró (HKLM) y su ejecutable sigue ahí.
    static bool Installed(string commandKey)
    {
        string command = Read(HkeyLocalMachine, commandKey, null);
        if (string.IsNullOrEmpty(command) || command[0] != '"') return false;
        int end = command.IndexOf('"', 1);
        return end > 1 && File.Exists(command.Substring(1, end - 1));
    }

    // Escribe un REG_SZ si no tenía ya ese valor. True si ha cambiado algo.
    static bool Write(string key, string name, string value)
    {
        if (Read(HkeyCurrentUser, key, name) == value) return false;
        byte[] data = Encoding.Unicode.GetBytes(value + "\0");
        int error = RegSetKeyValueW(HkeyCurrentUser, key, name, RegSz, data, data.Length);
        if (error != 0) throw new IOException($"RegSetKeyValueW {key}: error {error}");
        return true;
    }

    // Un REG_SZ, o null si no existe.
    static string Read(IntPtr root, string key, string name)
    {
        int size = 0;
        if (RegGetValueW(root, key, name, RrfRtRegSz, IntPtr.Zero, null, ref size) != 0 || size <= 0) return null;
        var buffer = new byte[size];
        if (RegGetValueW(root, key, name, RrfRtRegSz, IntPtr.Zero, buffer, ref size) != 0) return null;
        return Encoding.Unicode.GetString(buffer, 0, Math.Max(0, size - 2)).TrimEnd('\0');
    }

    static string OwnExecutable()
    {
        var path = new StringBuilder(32768);
        int length = GetModuleFileNameW(IntPtr.Zero, path, path.Capacity);
        return length > 0 && length < path.Capacity ? path.ToString() : null;
    }

    static void Notify() => SHChangeNotify(ShcneAssocChanged, 0, IntPtr.Zero, IntPtr.Zero);

    const int RegSz = 1;
    const int RrfRtRegSz = 0x00000002;
    const int ShcneAssocChanged = 0x08000000;

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    static extern int RegGetValueW(IntPtr key, string subKey, string value, int flags, IntPtr type, byte[] data, ref int size);

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    static extern int RegSetKeyValueW(IntPtr key, string subKey, string value, int type, byte[] data, int size);

    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    static extern int RegDeleteTreeW(IntPtr key, string subKey);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern int GetModuleFileNameW(IntPtr module, StringBuilder path, int size);

    [DllImport("shell32")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
#endif
