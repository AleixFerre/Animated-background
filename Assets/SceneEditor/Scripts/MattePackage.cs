using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using CompressionLevel = System.IO.Compression.CompressionLevel;

/// <summary>
/// El archivo .matte: una escena del editor para guardarla aparte, pasarla a otra persona o subirla al
/// Workshop. Es un zip con exactamente tres archivos:
///   manifest.json   formato, programa y versión, fecha, título, descripción, si se puede remezclar, y el
///                   tamaño y SHA-256 de los otros dos
///   scene.json      el <see cref="SceneDoc"/>
///   thumbnail.png   la miniatura (<see cref="ThumbnailWidth"/>×<see cref="ThumbnailHeight"/>, sin la persona)
/// Los publicados en el Workshop llevan un cuarto, <c>signature</c>: 64 bytes de Ed25519 sobre los bytes exactos
/// de manifest.json, que la API firma al aceptar la escena (y entonces el manifiesto también dice id, versión,
/// autor y fecha de publicación). Con la firma bien, los hashes del manifiesto atan scene.json y la miniatura.
///
/// Al abrir uno, nada se da por bueno: tamaño del archivo y de cada parte con tope (leyendo de verdad, no lo
/// que diga el zip), ni más ni menos partes que esas tres (o cuatro con la firma), la firma de una clave de
/// confianza (<see cref="WorkshopKeys"/>) si la lleva, hashes que cuadren, PNG de verdad, JSON con números
/// finitos y dentro de rango (<see cref="SceneDoc.FromJson"/> estricto) y solo piezas del catálogo. Solo
/// lleva datos: no hay nada que se ejecute.
/// </summary>
public static class MattePackage
{
    public const string Extension = ".matte";
    public const int Format = 1;
    public const int ThumbnailWidth = 480, ThumbnailHeight = 270;
    public const int MaxTitleLength = 60;

    public const int MaxDescriptionLength = 300;

    const string ManifestName = "manifest.json", SceneName = "scene.json", ThumbnailName = "thumbnail.png";
    const string SignatureName = "signature";
    const int MaxPackageBytes = 1024 * 1024, MaxManifestBytes = 4 * 1024, MaxThumbnailBytes = 512 * 1024;
    // La firma se lee con algo de margen para decir "inválida" (no "demasiado grande") si no mide 64 bytes.
    const int MaxSignatureBytes = 1024;
    static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>Por qué no se pudo abrir un archivo. Cada uno tiene su texto en la tabla UI (matte.*).</summary>
    public enum Problem
    {
        /// <summary>No es un .matte o está roto o tocado.</summary>
        Invalid,
        /// <summary>Pasa de los topes de tamaño.</summary>
        TooBig,
        /// <summary>Hecho con una versión más nueva (formato o piezas que esta no tiene).</summary>
        Newer,
    }

    public sealed class LoadError : System.Exception
    {
        public readonly Problem Problem;
        public LoadError(Problem problem, string detail) : base(detail) => Problem = problem;
        public string UiKey => Problem switch
        {
            Problem.TooBig => "matte.too_big",
            Problem.Newer => "matte.newer",
            _ => "matte.invalid",
        };
    }

    // ---------- escribir ----------

    /// <summary>
    /// El .matte de esa escena, sin firmar. <paramref name="description"/>, <paramref name="remixable"/> y
    /// <paramref name="remixOf"/> (el id del Workshop de la escena original, o null) son para publicarla: la API
    /// los lee del manifiesto.
    /// </summary>
    public static byte[] Pack(SceneDoc doc, byte[] thumbnailPng, string title, string description = "", bool remixable = true,
        string remixOf = null)
    {
        var scene = Encoding.UTF8.GetBytes(doc.ToJson());
        var manifest = new WrittenManifest
        {
            format = Format,
            app = "Matte Studio",
            appVersion = Application.version,
            created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            title = CleanTitle(title),
            description = CleanText(description, MaxDescriptionLength),
            remixable = remixable,
            remixOf = remixOf ?? "",
            files = new List<FileEntry> { Entry(SceneName, scene), Entry(ThumbnailName, thumbnailPng) },
        };

        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            Write(zip, ManifestName, Encoding.UTF8.GetBytes(JsonUtility.ToJson(manifest, true)), CompressionLevel.Optimal);
            Write(zip, SceneName, scene, CompressionLevel.Optimal);
            Write(zip, ThumbnailName, thumbnailPng, CompressionLevel.NoCompression); // el PNG ya va comprimido
        }
        return memory.ToArray();
    }

    /// <summary>Lo escribe a un archivo aparte y lo cambia por el de destino: a medias no queda nada roto.</summary>
    public static void Save(string path, byte[] package)
    {
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, package);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }

    static FileEntry Entry(string name, byte[] data) => new() { name = name, size = data.Length, sha256 = Sha256(data) };

    static void Write(ZipArchive zip, string name, byte[] data, CompressionLevel level)
    {
        var entry = zip.CreateEntry(name, level);
        entry.LastWriteTime = DateTimeOffset.UtcNow;
        using var stream = entry.Open();
        stream.Write(data, 0, data.Length);
    }

    // ---------- leer ----------

    /// <summary>Lo que dice el manifiesto de un .matte publicado en el Workshop. Solo se rellena si la firma es
    /// buena: sin firma, cualquiera podría escribir ahí lo que quisiera.</summary>
    public sealed class Published
    {
        /// <summary>Id de la escena en el Workshop (un UUID en minúsculas).</summary>
        public string id;
        public int version;
        /// <summary>Id público del autor ("a_…"), o null si borró su cuenta.</summary>
        public string author;
        public string description;
        public bool remixable;
        /// <summary>Id de la escena original si es una remezcla, o null.</summary>
        public string remixOf;
        /// <summary>Fecha de publicación tal como viene (ISO 8601), o "".</summary>
        public string published;
    }

    /// <summary>Lo que trae un .matte que se ha podido aceptar. <see cref="title"/> puede ser null (los de antes no
    /// lo llevan). <see cref="published"/> no es null solo si venía firmado por el Workshop.</summary>
    public readonly struct Contents
    {
        public readonly SceneDoc doc;
        public readonly byte[] thumbnailPng;
        public readonly string title;
        public readonly Published published;

        public Contents(SceneDoc doc, byte[] thumbnailPng, string title, Published published = null)
        {
            this.doc = doc;
            this.thumbnailPng = thumbnailPng;
            this.title = title;
            this.published = published;
        }

        /// <summary>Venía con una firma buena del Workshop.</summary>
        public bool Signed => published != null;
    }

    /// <summary>
    /// La escena, la miniatura y el título de ese archivo. Lanza <see cref="LoadError"/> si no se puede aceptar.
    /// <paramref name="knownPiece"/> dice si un id es del catálogo de esta versión. Si lleva firma, tiene que ser
    /// de una de las claves del Workshop (<see cref="WorkshopKeys.Trusted"/>).
    /// </summary>
    public static Contents Load(string path, Func<string, bool> knownPiece) => Load(path, knownPiece, WorkshopKeys.Trusted);

    /// <summary>Como <see cref="Load(string, Func{string, bool})"/>, aceptando firmas solo de esas claves (32
    /// bytes cada una). Solo MatteCorpusCheck pasa otras: las de prueba del corpus.</summary>
    public static Contents Load(string path, Func<string, bool> knownPiece, IReadOnlyList<byte[]> trustedKeys)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new LoadError(Problem.Invalid, "no existe");
        if (info.Length > MaxPackageBytes) throw new LoadError(Problem.TooBig, $"{info.Length} bytes");
        return Unpack(File.ReadAllBytes(path), knownPiece, trustedKeys);
    }

    public static Contents Unpack(byte[] package, Func<string, bool> knownPiece) => Unpack(package, knownPiece, WorkshopKeys.Trusted);

    public static Contents Unpack(byte[] package, Func<string, bool> knownPiece, IReadOnlyList<byte[]> trustedKeys)
    {
        if (package.Length > MaxPackageBytes) throw new LoadError(Problem.TooBig, $"{package.Length} bytes");

        var parts = new Dictionary<string, byte[]>();
        try
        {
            using var zip = new ZipArchive(new MemoryStream(package, false), ZipArchiveMode.Read);
            if (zip.Entries.Count != 3 && zip.Entries.Count != 4) throw new LoadError(Problem.Invalid, $"{zip.Entries.Count} partes");
            foreach (var entry in zip.Entries)
            {
                int limit = entry.FullName switch
                {
                    ManifestName => MaxManifestBytes,
                    SceneName => SceneDoc.MaxBytes,
                    ThumbnailName => MaxThumbnailBytes,
                    SignatureName => MaxSignatureBytes,
                    _ => throw new LoadError(Problem.Invalid, $"parte desconocida '{entry.FullName}'"),
                };
                if (parts.ContainsKey(entry.FullName)) throw new LoadError(Problem.Invalid, $"'{entry.FullName}' repetida");
                try
                {
                    parts[entry.FullName] = ReadLimited(entry, limit);
                }
                catch (LoadError) when (entry.FullName == SignatureName)
                {
                    throw new LoadError(Problem.Invalid, "firma que no mide 64 bytes");
                }
            }
        }
        catch (System.Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            throw new LoadError(Problem.Invalid, "zip roto: " + e.Message);
        }
        // Las tres de siempre, y la firma solo como cuarta.
        bool signed = parts.ContainsKey(SignatureName);
        if (parts.Count != (signed ? 4 : 3)) throw new LoadError(Problem.Invalid, "faltan partes");

        // La firma, lo primero: sobre los bytes exactos del manifiesto, de una clave de confianza.
        if (signed)
        {
            var signature = parts[SignatureName];
            if (signature.Length != Ed25519.SignatureSize) throw new LoadError(Problem.Invalid, $"firma de {signature.Length} bytes");
            if (!WorkshopKeys.Verify(trustedKeys, parts[ManifestName], signature))
                throw new LoadError(Problem.Invalid, "firma que no es del Workshop o manifiesto cambiado");
        }

        // El manifiesto: formato que entendemos y hashes que cuadran.
        Manifest manifest;
        try
        {
            manifest = JsonUtility.FromJson<Manifest>(Text(parts[ManifestName]));
        }
        catch (ArgumentException e)
        {
            throw new LoadError(Problem.Invalid, "manifest.json: " + e.Message);
        }
        if (manifest == null || manifest.format < 1) throw new LoadError(Problem.Invalid, "manifest.json sin formato");
        if (manifest.format > Format) throw new LoadError(Problem.Newer, $"formato {manifest.format}");
        if (manifest.files == null || manifest.files.Count != 2) throw new LoadError(Problem.Invalid, "manifest.json sin archivos");
        foreach (var name in new[] { SceneName, ThumbnailName })
        {
            var listed = manifest.files.Find(f => f != null && f.name == name)
                         ?? throw new LoadError(Problem.Invalid, $"'{name}' no está en el manifiesto");
            var data = parts[name];
            if (listed.size != data.Length || !string.Equals(listed.sha256, Sha256(data), StringComparison.OrdinalIgnoreCase))
                throw new LoadError(Problem.Invalid, $"'{name}' no cuadra con el manifiesto");
        }

        // La miniatura: un PNG de verdad y de un tamaño razonable.
        var thumbnail = parts[ThumbnailName];
        if (!IsPng(thumbnail, out int width, out int height) || width < 1 || height < 1 || width > 1920 || height > 1080)
            throw new LoadError(Problem.Invalid, "thumbnail.png no es un PNG válido");

        // La escena: estricta, de un formato que entendemos y con piezas y animaciones que existen.
        var doc = SceneDoc.Read(Text(parts[SceneName]), strict: true, out var newer);
        if (newer != null) throw new LoadError(Problem.Newer, "scene.json: " + newer);
        if (doc == null) throw new LoadError(Problem.Invalid, "scene.json no se puede leer");
        if (Array.IndexOf(SceneDoc.KnownEnvironments, doc.environment) < 0)
            throw new LoadError(Problem.Newer, $"entorno desconocido '{doc.environment}'");
        if (doc.pieces.Count > SceneDoc.MaxPieces) throw new LoadError(Problem.TooBig, $"{doc.pieces.Count} piezas");
        var unknown = doc.pieces.Find(p => !knownPiece(p.piece));
        if (unknown != null) throw new LoadError(Problem.Newer, $"pieza desconocida '{unknown.piece}'");
        Published published = null;
        if (signed)
        {
            published = new Published
            {
                id = manifest.id ?? "",
                version = manifest.version,
                author = string.IsNullOrEmpty(manifest.author) ? null : manifest.author,
                description = CleanText(manifest.description, MaxDescriptionLength),
                remixable = manifest.remixable,
                remixOf = string.IsNullOrEmpty(manifest.remixOf) ? null : manifest.remixOf,
                published = manifest.published ?? "",
            };
        }
        return new Contents(doc, thumbnail, string.IsNullOrEmpty(manifest.title) ? null : CleanTitle(manifest.title), published);
    }

    /// <summary>Un título que se puede enseñar: sin saltos ni caracteres de control, sin espacios de más y de
    /// <see cref="MaxTitleLength"/> caracteres como mucho. Null o vacío: "".</summary>
    public static string CleanTitle(string title) => CleanText(title, MaxTitleLength);

    /// <summary>Como <see cref="CleanTitle"/>, con otro largo máximo (la descripción: <see cref="MaxDescriptionLength"/>).
    /// Es lo que hace la API (cleanTitle) con el título, la descripción y el motivo de una denuncia.</summary>
    public static string CleanText(string title, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        var text = new StringBuilder(title.Length);
        foreach (char c in title) text.Append(char.IsControl(c) ? ' ' : c);
        var clean = string.Join(" ", text.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > maxLength) clean = clean.Substring(0, maxLength).TrimEnd();
        // No partir un emoji (par sustituto) por la mitad.
        if (clean.Length > 0 && char.IsHighSurrogate(clean[^1])) clean = clean[..^1];
        return clean;
    }

    // Lee la parte sin pasar del tope, diga lo que diga el zip de su tamaño (zip bomb).
    static byte[] ReadLimited(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length > limit) throw new LoadError(Problem.TooBig, $"'{entry.FullName}' {entry.Length} bytes");
        using var stream = entry.Open();
        var buffer = new byte[limit + 1];
        int total = 0, read;
        while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0) total += read;
        if (total > limit) throw new LoadError(Problem.TooBig, $"'{entry.FullName}' pasa de {limit} bytes");
        Array.Resize(ref buffer, total);
        return buffer;
    }

    static string Text(byte[] data)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(data);
        }
        catch (ArgumentException)
        {
            throw new LoadError(Problem.Invalid, "texto que no es UTF-8");
        }
    }

    static bool IsPng(byte[] data, out int width, out int height)
    {
        width = height = 0;
        // Firma, y el primer bloque tiene que ser IHDR con el ancho y el alto.
        if (data.Length < 33) return false;
        for (int i = 0; i < PngSignature.Length; i++)
            if (data[i] != PngSignature[i]) return false;
        if (data[12] != 'I' || data[13] != 'H' || data[14] != 'D' || data[15] != 'R') return false;
        width = BigEndian(data, 16);
        height = BigEndian(data, 20);
        return true;
    }

    static int BigEndian(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];

    static string Sha256(byte[] data)
    {
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(data);
        var text = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) text.Append(b.ToString("x2"));
        return text.ToString();
    }

    // Lo que se lee: lo que escribe Pack y lo que añade la API al publicar. Los campos que no están aquí se ignoran.
    [Serializable]
    sealed class Manifest
    {
        public int format;
        public string app;
        public string appVersion;
        public string created;
        public string title;
        public string description;
        public string id;
        public int version;
        public string author;
        public string remixOf;
        public bool remixable;
        public string published;
        public List<FileEntry> files;
    }

    // Lo que escribe Pack (sin id, versión ni autor: esos los pone la API al publicar, nunca la app).
    [Serializable]
    sealed class WrittenManifest
    {
        public int format;
        public string app;
        public string appVersion;
        public string created;
        public string title;
        public string description;
        public bool remixable;
        public string remixOf;
        public List<FileEntry> files;
    }

    [Serializable]
    sealed class FileEntry
    {
        public string name;
        public int size;
        public string sha256;
    }
}
