using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// "Mis escenas": las escenas hechas en el editor (<see cref="SceneEditorController"/>) o importadas de un .matte.
/// Salen en el menú junto a los fondos de Matte Studio y se usan igual que ellos (<see cref="SceneSwitcher"/>).
///
/// Cada una en su carpeta, persistentDataPath/Scenes/&lt;id&gt;/:
///   scene.json      el <see cref="SceneDoc"/>
///   thumbnail.png   la miniatura (la de la cámara de la escena, sin la persona), si ya la tiene
///   info.json       título y fechas, y lo del Workshop: su id allí si se ha publicado, la descripción y si se
///                   puede remezclar (lo que se puso al publicarla, para la próxima versión)
/// El id es un GUID sin guiones: solo letras y números, así no se puede salir de la carpeta.
///
/// El borrador único de la versión anterior (Drafts/draft.json) pasa a ser la primera escena.
/// </summary>
// La lista y el evento los vacía ResetStatics en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MyScenes
{
    public sealed class Entry
    {
        public string id;
        public string title;
        public DateTime created, modified;
        /// <summary>Id de la escena en el Workshop si ya se ha subido (las siguientes subidas son versiones nuevas
        /// de esa), o null.</summary>
        public string workshopId;
        public string description = "";
        public bool remixable = true;
    }

    /// <summary>Alguna escena se ha creado, cambiado de nombre, guardado o borrado.</summary>
    public static event Action Changed;

    static string Root => Path.Combine(Application.persistentDataPath, "Scenes");
    static string OldDraft => Path.Combine(Application.persistentDataPath, "Drafts", "draft.json");
    static readonly Regex IdPattern = new("^[0-9a-f]{32}$");

    static List<Entry> _cache;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _cache = null;
        Changed = null;
    }

    /// <summary>Todas, la más nueva primero (por fecha de creación: el orden no cambia al editar).</summary>
    public static IReadOnlyList<Entry> All
    {
        get
        {
            if (_cache != null) return _cache;
            MigrateOldDraft();
            _cache = new List<Entry>();
            if (Directory.Exists(Root))
            {
                foreach (var folder in Directory.GetDirectories(Root))
                {
                    string id = Path.GetFileName(folder);
                    if (!IdPattern.IsMatch(id) || !File.Exists(ScenePath(id))) continue;
                    _cache.Add(ReadInfo(id));
                }
            }
            _cache.Sort((a, b) => b.created.CompareTo(a.created));
            return _cache;
        }
    }

    public static Entry Find(string id) => id == null ? null : ((List<Entry>)All).Find(e => e.id == id);

    public static bool Exists(string id) => Find(id) != null;

    /// <summary>La última que se ha guardado, o null si no hay ninguna.</summary>
    public static Entry MostRecent
    {
        get
        {
            Entry best = null;
            foreach (var entry in All)
                if (best == null || entry.modified > best.modified) best = entry;
            return best;
        }
    }

    public static string ThumbnailPath(string id) => Path.Combine(Folder(id), "thumbnail.png");

    /// <summary>
    /// La escena, o null si no está o no se puede leer (se lee sin ser estricto, como un borrador). Una que no se
    /// puede leer se copia a scene.unreadable.json, para poder mirarla aunque luego se guarde encima.
    /// </summary>
    public static SceneDoc Load(string id)
    {
        try
        {
            if (!Exists(id)) return null;
            var doc = SceneDoc.FromJson(File.ReadAllText(ScenePath(id)));
            if (doc == null) File.Copy(ScenePath(id), Path.Combine(Folder(id), "scene.unreadable.json"), true);
            return doc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"MyScenes: no se pudo leer '{id}': {e.Message}");
            return null;
        }
    }

    /// <summary>Una escena nueva con ese título (vacío: "Mi escena", "Mi escena 2"…). Devuelve su id.</summary>
    public static string Create(string title, SceneDoc doc, byte[] thumbnailPng = null)
    {
        string id = Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Folder(id));
        var now = DateTime.UtcNow;
        var entry = new Entry { id = id, title = FreeTitle(title), created = now, modified = now };
        WriteAtomic(ScenePath(id), doc.ToJson());
        if (thumbnailPng != null) WriteAtomic(ThumbnailPath(id), thumbnailPng);
        WriteInfo(entry);
        _ = All; // carga la lista si no estaba
        _cache.Insert(0, entry);
        Changed?.Invoke();
        return id;
    }

    public static void Save(string id, SceneDoc doc, byte[] thumbnailPng = null)
    {
        var entry = Find(id) ?? throw new IOException($"la escena '{id}' ya no está");
        WriteAtomic(ScenePath(id), doc.ToJson());
        if (thumbnailPng != null) WriteAtomic(ThumbnailPath(id), thumbnailPng);
        entry.modified = DateTime.UtcNow;
        WriteInfo(entry);
        Changed?.Invoke();
    }

    /// <summary>Lo del Workshop de esa escena: su id allí (null: se olvida) y lo que se puso al publicarla.</summary>
    public static void SetWorkshop(string id, string workshopId, string description, bool remixable)
    {
        var entry = Find(id);
        if (entry == null) return;
        entry.workshopId = string.IsNullOrEmpty(workshopId) ? null : workshopId;
        entry.description = MattePackage.CleanText(description, MattePackage.MaxDescriptionLength);
        entry.remixable = remixable;
        WriteInfo(entry);
        Changed?.Invoke();
    }

    public static void Rename(string id, string title)
    {
        var entry = Find(id);
        title = MattePackage.CleanTitle(title);
        if (entry == null || title.Length == 0 || title == entry.title) return;
        entry.title = title;
        WriteInfo(entry);
        Changed?.Invoke();
    }

    /// <summary>Una copia con el título "&lt;título&gt; (copia)". Devuelve su id, o null si no se pudo.</summary>
    public static string Duplicate(string id, string copySuffix)
    {
        var entry = Find(id);
        var doc = Load(id);
        if (entry == null || doc == null) return null;
        byte[] thumbnail = File.Exists(ThumbnailPath(id)) ? File.ReadAllBytes(ThumbnailPath(id)) : null;
        return Create($"{entry.title} {copySuffix}", doc, thumbnail);
    }

    public static void Delete(string id)
    {
        if (!Exists(id)) return;
        Directory.Delete(Folder(id), true);
        _cache.RemoveAll(e => e.id == id);
        Changed?.Invoke();
    }

    /// <summary>Un título libre a partir de ese: si ya hay uno igual, con " 2", " 3"…</summary>
    public static string FreeTitle(string title)
    {
        title = MattePackage.CleanTitle(title);
        if (title.Length == 0) title = UiText.Get("editor.default_name");
        string candidate = title;
        for (int i = 2; ((List<Entry>)All).Exists(e => string.Equals(e.title, candidate, StringComparison.CurrentCultureIgnoreCase)); i++)
            candidate = $"{title} {i}";
        return candidate;
    }

    // ---------- archivos ----------

    static string Folder(string id)
    {
        if (id == null || !IdPattern.IsMatch(id)) throw new ArgumentException($"id de escena no válido: '{id}'");
        return Path.Combine(Root, id);
    }

    static string ScenePath(string id) => Path.Combine(Folder(id), "scene.json");
    static string InfoPath(string id) => Path.Combine(Folder(id), "info.json");

    static Entry ReadInfo(string id)
    {
        var entry = new Entry { id = id };
        var fallback = File.GetLastWriteTimeUtc(ScenePath(id));
        try
        {
            var info = File.Exists(InfoPath(id)) ? JsonUtility.FromJson<Info>(File.ReadAllText(InfoPath(id))) : null;
            entry.title = MattePackage.CleanTitle(info?.title);
            entry.created = Date(info?.created, fallback);
            entry.modified = Date(info?.modified, fallback);
            entry.workshopId = WorkshopIndex.IsSceneId(info?.workshopId) ? info.workshopId : null;
            entry.description = MattePackage.CleanText(info?.description, MattePackage.MaxDescriptionLength);
            entry.remixable = info == null || !info.notRemixable;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            entry.created = entry.modified = fallback;
        }
        if (string.IsNullOrEmpty(entry.title)) entry.title = UiText.Get("editor.default_name");
        return entry;
    }

    static void WriteInfo(Entry entry) => WriteAtomic(InfoPath(entry.id), JsonUtility.ToJson(new Info
    {
        title = entry.title,
        created = entry.created.ToString("o"),
        modified = entry.modified.ToString("o"),
        workshopId = entry.workshopId ?? "",
        description = entry.description ?? "",
        notRemixable = !entry.remixable,
    }, true));

    static DateTime Date(string text, DateTime fallback) =>
        DateTime.TryParse(text, null, System.Globalization.DateTimeStyles.RoundtripKind, out var date) ? date.ToUniversalTime() : fallback;

    // Primero a un archivo aparte y luego se cambia: si se corta a medias, el de antes sigue bien.
    static void WriteAtomic(string path, string text) => WriteAtomic(path, new System.Text.UTF8Encoding(false).GetBytes(text));

    static void WriteAtomic(string path, byte[] data)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, data);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }

    // El borrador de antes (uno solo) pasa a ser una escena de la lista. Se deja al lado como .migrated.json.
    static void MigrateOldDraft()
    {
        try
        {
            if (!File.Exists(OldDraft)) return;
            var doc = SceneDoc.FromJson(File.ReadAllText(OldDraft));
            File.Copy(OldDraft, Path.ChangeExtension(OldDraft, ".migrated.json"), true);
            File.Delete(OldDraft);
            if (doc == null || doc.pieces.Count == 0) return;
            string id = Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(Folder(id));
            var now = DateTime.UtcNow;
            WriteAtomic(ScenePath(id), doc.ToJson());
            WriteInfo(new Entry { id = id, title = UiText.Get("editor.default_name"), created = now, modified = now });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"MyScenes: no se pudo pasar el borrador a la lista: {e.Message}");
        }
    }

    [Serializable]
    sealed class Info
    {
        public string title;
        public string created;
        public string modified;
        public string workshopId;
        public string description;
        // Al revés, para que las escenas de antes (sin el campo) salgan remezclables.
        public bool notRemixable;
    }
}
