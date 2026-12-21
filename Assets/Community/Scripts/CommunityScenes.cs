using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// "Comunidad": las escenas bajadas del Workshop. Salen en su pestaña del menú (<see cref="ControlMenu"/>) y se
/// usan como fondo igual que las de "Mis escenas" (<see cref="SceneSwitcher.PlayUserScene"/>), pero no se editan.
///
/// Cada una en su carpeta, persistentDataPath/Community/&lt;id&gt;/ (el id es el del Workshop, un UUID):
///   &lt;versión&gt;.matte   el paquete firmado, tal cual llegó
///   thumbnail.png       su miniatura, sacada del paquete
///   info.json           id, versión, título, autor, huella y fecha
/// Lo que se guarda es el .matte firmado: cada vez que se va a enseñar se vuelve a comprobar entero (firma,
/// huellas, escena y piezas), por si alguien lo tocó en el disco.
///
/// Al instalar, nada se da por bueno: la huella (SHA-256) y el tamaño tienen que ser los del índice firmado
/// (<see cref="WorkshopIndex"/>), la firma de una clave del Workshop (<see cref="WorkshopKeys"/>), y el id y la
/// versión del manifiesto firmado, los que se pidieron. Con el índice (<see cref="Sync"/>) se borran las que ya
/// no están publicadas y se marcan las que tienen versión nueva.
/// </summary>
// La lista y el evento los vacía ResetStatics en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class CommunityScenes
{
    public sealed class Entry
    {
        public string id;
        public int version;
        public string title;
        /// <summary>Nombre público del autor, o "" (cuenta borrada).</summary>
        public string author;
        public string sha256;
        public DateTime installed;
        /// <summary>La versión publicada según el último índice, si es más nueva que la instalada; si no, 0.</summary>
        public int update;
    }

    /// <summary>No se pudo instalar: lo que llegó no es lo que dice el índice.</summary>
    public sealed class InstallError : Exception
    {
        public InstallError(string message) : base(message)
        {
        }
    }

    /// <summary>Alguna se ha instalado, actualizado o borrado.</summary>
    public static event Action Changed;

    static string Root => Path.Combine(Application.persistentDataPath, "Community");

    static List<Entry> _cache;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _cache = null;
        Changed = null;
    }

    /// <summary>Todas, la última instalada primero.</summary>
    public static IReadOnlyList<Entry> All
    {
        get
        {
            if (_cache != null) return _cache;
            _cache = new List<Entry>();
            if (Directory.Exists(Root))
            {
                foreach (var folder in Directory.GetDirectories(Root))
                {
                    string id = Path.GetFileName(folder);
                    if (!WorkshopIndex.IsSceneId(id)) continue;
                    var entry = ReadInfo(id);
                    if (entry != null && File.Exists(PackagePath(entry))) _cache.Add(entry);
                }
            }
            _cache.Sort((a, b) => b.installed.CompareTo(a.installed));
            return _cache;
        }
    }

    /// <summary>Es un id de "Comunidad" (los de "Mis escenas" no tienen guiones).</summary>
    public static bool IsCommunityId(string id) => WorkshopIndex.IsSceneId(id);

    public static Entry Find(string id) => id == null ? null : ((List<Entry>)All).Find(e => e.id == id);

    public static bool Exists(string id) => Find(id) != null;

    public static string ThumbnailPath(string id) => Path.Combine(Folder(id), "thumbnail.png");

    /// <summary>
    /// Comprueba y guarda la escena bajada. <paramref name="expected"/> es su línea del índice firmado. Lanza
    /// <see cref="InstallError"/> si no es lo que dice el índice y <see cref="MattePackage.LoadError"/> si el
    /// paquete no se puede aceptar. Las piezas se comprueban contra el catálogo al enseñarla (<see cref="LoadDoc"/>):
    /// el catálogo solo está cargado en la escena del editor.
    /// </summary>
    public static Entry Install(byte[] matte, WorkshopIndex.Entry expected, string authorName)
    {
        if (matte == null || matte.Length != expected.size || Sha256(matte) != expected.sha256)
            throw new InstallError("la descarga no es la del índice");
        var contents = MattePackage.Unpack(matte, _ => true, WorkshopKeys.Trusted);
        if (!contents.Signed) throw new InstallError("la descarga no viene firmada");
        if (contents.published.id != expected.id || contents.published.version != expected.version)
            throw new InstallError("el paquete dice otra escena u otra versión");

        var previous = Find(expected.id);
        var entry = new Entry
        {
            id = expected.id,
            version = expected.version,
            title = contents.title ?? "",
            author = MattePackage.CleanTitle(authorName ?? ""),
            sha256 = expected.sha256,
            installed = previous?.installed ?? DateTime.UtcNow,
        };
        Directory.CreateDirectory(Folder(entry.id));
        WriteAtomic(PackagePath(entry), matte);
        WriteAtomic(ThumbnailPath(entry.id), contents.thumbnailPng);
        WriteInfo(entry);
        // La versión de antes ya no hace falta.
        if (previous != null && previous.version != entry.version) TryDelete(PackagePath(previous));

        _ = All;
        _cache.RemoveAll(e => e.id == entry.id);
        _cache.Insert(0, entry);
        _cache.Sort((a, b) => b.installed.CompareTo(a.installed));
        Changed?.Invoke();
        return entry;
    }

    /// <summary>
    /// La escena, comprobada otra vez desde el disco con el catálogo de esta versión. Lanza
    /// <see cref="MattePackage.LoadError"/> (p. ej. Newer si usa piezas que esta versión no tiene).
    /// </summary>
    public static MattePackage.Contents LoadDoc(string id, Func<string, bool> knownPiece)
    {
        var entry = Find(id) ?? throw new MattePackage.LoadError(MattePackage.Problem.Invalid, "no está instalada");
        var contents = MattePackage.Load(PackagePath(entry), knownPiece, WorkshopKeys.Trusted);
        if (!contents.Signed || contents.published.id != entry.id || contents.published.version != entry.version)
            throw new MattePackage.LoadError(MattePackage.Problem.Invalid, "el paquete instalado no es el que era");
        return contents;
    }

    public static void Delete(string id)
    {
        if (!Exists(id)) return;
        Directory.Delete(Folder(id), true);
        _cache.RemoveAll(e => e.id == id);
        Changed?.Invoke();
    }

    /// <summary>Lo que hay que hacer con las instaladas según el índice: borrar las retiradas o que ya no están
    /// publicadas, y qué versión nueva tiene cada una de las que han cambiado.</summary>
    public static (List<string> remove, Dictionary<string, int> updates) Plan(IEnumerable<(string id, int version)> installed,
        WorkshopIndex index)
    {
        var remove = new List<string>();
        var updates = new Dictionary<string, int>();
        foreach (var (id, version) in installed)
        {
            if (index.IsWithdrawn(id) || !index.Scenes.TryGetValue(id, out var published)) remove.Add(id);
            else if (published.version > version) updates[id] = published.version;
        }
        return (remove, updates);
    }

    /// <summary>Aplica el índice: borra de este ordenador las que salieron del Workshop y marca las que tienen
    /// versión nueva (<see cref="Entry.update"/>). Devuelve cuántas se borraron.</summary>
    public static int Sync(WorkshopIndex index)
    {
        var installed = new List<(string, int)>();
        foreach (var entry in All) installed.Add((entry.id, entry.version));
        var (remove, updates) = Plan(installed, index);
        int removed = 0;
        foreach (var id in remove)
        {
            try
            {
                Delete(id);
                removed++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"CommunityScenes: no se pudo borrar '{id}': {e.Message}");
            }
        }
        bool changed = false;
        foreach (var entry in All)
        {
            int update = updates.TryGetValue(entry.id, out var version) ? version : 0;
            if (entry.update == update) continue;
            entry.update = update;
            changed = true;
            try
            {
                WriteInfo(entry);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"CommunityScenes: no se pudo guardar '{entry.id}': {e.Message}");
            }
        }
        if (changed) Changed?.Invoke();
        return removed;
    }

    // ---------- archivos ----------

    static string Folder(string id)
    {
        if (!WorkshopIndex.IsSceneId(id)) throw new ArgumentException($"id de escena no válido: '{id}'");
        return Path.Combine(Root, id);
    }

    static string PackagePath(Entry entry) => Path.Combine(Folder(entry.id), $"{Math.Max(1, entry.version)}{MattePackage.Extension}");
    static string InfoPath(string id) => Path.Combine(Folder(id), "info.json");

    static Entry ReadInfo(string id)
    {
        try
        {
            var info = JsonUtility.FromJson<Info>(File.ReadAllText(InfoPath(id)));
            if (info == null || info.id != id || info.version < 1) return null;
            return new Entry
            {
                id = id,
                version = info.version,
                title = MattePackage.CleanTitle(info.title),
                author = MattePackage.CleanTitle(info.author),
                sha256 = info.sha256 ?? "",
                installed = DateTime.TryParse(info.installed, null, System.Globalization.DateTimeStyles.RoundtripKind, out var date)
                    ? date.ToUniversalTime()
                    : DateTime.MinValue,
                update = Math.Max(0, info.update),
            };
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static void WriteInfo(Entry entry) => WriteAtomic(InfoPath(entry.id), new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(new Info
    {
        id = entry.id,
        version = entry.version,
        title = entry.title,
        author = entry.author,
        sha256 = entry.sha256,
        installed = entry.installed.ToString("o"),
        update = entry.update,
    }, true)));

    static void WriteAtomic(string path, byte[] data)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, data);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning($"CommunityScenes: no se pudo borrar {path}: {e.Message}");
        }
    }

    static string Sha256(byte[] data)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(data);
        var text = new StringBuilder(64);
        foreach (var b in hash) text.Append(b.ToString("x2"));
        return text.ToString();
    }

    [Serializable]
    sealed class Info
    {
        public string id;
        public int version;
        public string title;
        public string author;
        public string sha256;
        public string installed;
        public int update;
    }
}
