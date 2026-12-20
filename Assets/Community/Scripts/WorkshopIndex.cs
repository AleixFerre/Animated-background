using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// El índice firmado del Workshop (GET /index): qué escenas están publicadas (id, versión, huella SHA-256 y tamaño
/// del .matte firmado) y cuáles se han retirado. La app lo pide al abrir la galería y con él borra de este
/// ordenador las escenas que ya no están (<see cref="CommunityScenes"/>), avisa de versiones nuevas y comprueba
/// la huella de cada descarga.
///
/// La respuesta es <c>{ "payload": "&lt;texto JSON&gt;", "signature": "&lt;base64&gt;", "keyId": "…" }</c>. La firma
/// (Ed25519, <see cref="WorkshopKeys"/>) es sobre los bytes UTF-8 exactos de <c>payload</c>, así que primero se
/// comprueba la firma y solo después se lee el texto. El payload:
/// <c>{ "format": 1, "generated": "ISO 8601", "keyId": "…", "scenes": [{ "id", "version", "sha256", "size" }],
/// "withdrawn": [{ "id", "at" }] }</c> (src/app.ts y src/store.ts de la API).
/// </summary>
public sealed class WorkshopIndex
{
    public const int Format = 1;

    /// <summary>No se puede usar: mal formado, firma que no cuadra o formato más nuevo.</summary>
    public sealed class Error : Exception
    {
        /// <summary>El índice es de un formato más nuevo que esta versión de la app.</summary>
        public readonly bool Newer;

        public Error(string message, bool newer = false) : base(message) => Newer = newer;
    }

    public sealed class Entry
    {
        public string id;
        public int version;
        /// <summary>SHA-256 del .matte firmado, en hexadecimal (minúsculas).</summary>
        public string sha256;
        public long size;
    }

    public DateTime Generated { get; private set; }
    public string KeyId { get; private set; }
    /// <summary>Las publicadas, por id.</summary>
    public IReadOnlyDictionary<string, Entry> Scenes => _scenes;
    /// <summary>Cuántas retiradas lista.</summary>
    public int WithdrawnCount => _withdrawn.Count;

    /// <summary>Esa escena se ha retirado del Workshop.</summary>
    public bool IsWithdrawn(string id) => id != null && _withdrawn.Contains(id);

    readonly Dictionary<string, Entry> _scenes = new();
    readonly HashSet<string> _withdrawn = new();

    static readonly Regex SceneId = new("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
    static readonly Regex Sha256 = new("^[0-9a-f]{64}$");

    /// <summary>El índice de esa respuesta, si su firma es de una de esas claves. Lanza <see cref="Error"/>.</summary>
    public static WorkshopIndex Verify(string response, IReadOnlyList<byte[]> trustedKeys)
    {
        Dictionary<string, object> envelope;
        try
        {
            envelope = StrictJson.Parse(response ?? "") as Dictionary<string, object>;
        }
        catch (StrictJson.Error e)
        {
            throw new Error("respuesta que no es JSON: " + e.Message);
        }
        if (envelope == null || !envelope.TryGetValue("payload", out var p) || p is not string payload ||
            !envelope.TryGetValue("signature", out var s) || s is not string signatureText)
            throw new Error("respuesta sin payload o sin firma");

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureText);
        }
        catch (FormatException)
        {
            throw new Error("firma que no es base64");
        }
        byte[] signingKey = null;
        var message = Encoding.UTF8.GetBytes(payload);
        if (trustedKeys != null)
            foreach (var key in trustedKeys)
                if (Ed25519.Verify(key, message, signature))
                {
                    signingKey = key;
                    break;
                }
        if (signingKey == null) throw new Error("firma que no es del Workshop");

        // A partir de aquí el texto es del Workshop; aun así se lee con cuidado.
        Dictionary<string, object> root;
        try
        {
            root = StrictJson.Parse(payload) as Dictionary<string, object>;
        }
        catch (StrictJson.Error e)
        {
            throw new Error("payload que no es JSON: " + e.Message);
        }
        if (root == null) throw new Error("payload que no es un objeto");
        int format = Integer(root, "format");
        if (format < 1) throw new Error("payload sin formato");
        if (format > Format) throw new Error($"formato {format}", newer: true);

        var index = new WorkshopIndex
        {
            Generated = Date(root, "generated"),
            KeyId = root.TryGetValue("keyId", out var k) && k is string keyId ? keyId : "",
        };
        // El payload dice con qué clave se firmó: tiene que ser esa (no otra de la lista).
        if (index.KeyId != WorkshopKeys.KeyId(signingKey)) throw new Error("el payload dice otra clave");

        foreach (var item in List(root, "scenes"))
        {
            if (item is not Dictionary<string, object> scene) throw new Error("escena que no es un objeto");
            var entry = new Entry
            {
                id = Id(scene),
                version = Integer(scene, "version"),
                sha256 = scene.TryGetValue("sha256", out var h) && h is string hash ? hash.ToLowerInvariant() : "",
                size = Integer(scene, "size"),
            };
            if (entry.version < 1 || !Sha256.IsMatch(entry.sha256) || entry.size < 1) throw new Error($"escena '{entry.id}' mal descrita");
            if (!index._scenes.TryAdd(entry.id, entry)) throw new Error($"escena '{entry.id}' repetida");
        }
        foreach (var item in List(root, "withdrawn"))
        {
            if (item is not Dictionary<string, object> withdrawn) throw new Error("retirada que no es un objeto");
            index._withdrawn.Add(Id(withdrawn));
        }
        return index;
    }

    static string Id(Dictionary<string, object> item)
    {
        string id = item.TryGetValue("id", out var value) && value is string text ? text.ToLowerInvariant() : "";
        if (!SceneId.IsMatch(id)) throw new Error("id de escena no válido");
        return id;
    }

    /// <summary>Un id de escena del Workshop (UUID en minúsculas).</summary>
    public static bool IsSceneId(string id) => id != null && SceneId.IsMatch(id);

    static int Integer(Dictionary<string, object> item, string key)
    {
        if (!item.TryGetValue(key, out var value) || value is not double number || number != Math.Floor(number) ||
            number < 0 || number > int.MaxValue)
            return -1;
        return (int)number;
    }

    static List<object> List(Dictionary<string, object> root, string key) =>
        root.TryGetValue(key, out var value) && value is List<object> list ? list : throw new Error($"payload sin '{key}'");

    static DateTime Date(Dictionary<string, object> root, string key) =>
        root.TryGetValue(key, out var value) && value is string text &&
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : throw new Error($"payload sin '{key}'");
}
