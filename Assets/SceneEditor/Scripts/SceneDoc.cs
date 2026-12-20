using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Una escena hecha en el editor (<see cref="SceneEditorController"/>): solo datos. Cada pieza es el id de
/// una pieza del catálogo (<see cref="PieceCatalog"/>) con su posición, giro, tamaño y sus animaciones del
/// catálogo (<see cref="PieceAnimations"/>), y la cámara del fondo (<see cref="SceneCamera"/>: posición, giro y
/// campo de visión); nada de mallas, texturas ni código. Se guarda como JSON (el scene.json del paquete .matte,
/// <see cref="MattePackage"/>), con los números redondeados y los vectores como listas:
///   {"format":2,"environment":"env/sunset","camera":{"position":[0,0,0],"rotation":[0,0,0],"fov":40},
///    "pieces":[{"piece":"islands/large","position":[-20,-4,70],"rotation":[0,15,0],"scale":1,
///               "anims":[{"id":"anim/float","params":{"height":0.5,"period":6,"phase":0.37}}]}]}
///
/// Formatos: el 1 no tiene animaciones; el 2 añade "anims" a las piezas. Una escena sin animaciones se sigue
/// escribiendo con el 1, así la abren también las versiones de antes.
///
/// El JSON tiene un tope de <see cref="MaxBytes"/>: es lo que llena la barra de capacidad del editor.
/// </summary>
public sealed class SceneDoc
{
    public const int CurrentFormat = 2;
    public const int MaxBytes = 64 * 1024;
    public const int MaxPieces = 300;
    // Topes de un archivo de fuera: más lejos o más grande no tiene sentido en un fondo.
    public const double MaxCoordinate = 100000, MaxScale = 1000;
    const int MaxIdLength = 64;
    // Los entornos (cielo y luz) que hay en esta versión; uno que no esté es de una versión más nueva.
    public static readonly string[] KnownEnvironments = { "env/sunset" };

    public string environment = "env/sunset";
    public SceneCamera camera = new();
    public List<ScenePiece> pieces = new();

    /// <summary>El formato más antiguo que puede guardar esta escena.</summary>
    public int RequiredFormat => pieces.Exists(p => p.anims.Count > 0) ? 2 : 1;

    public SceneDoc Clone() => new()
    {
        environment = environment,
        camera = camera.Clone(),
        pieces = pieces.ConvertAll(p => p.Clone()),
    };

    // ---------- escribir ----------

    public string ToJson()
    {
        var json = new StringBuilder(256 + pieces.Count * 96);
        json.Append("{\"format\":").Append(RequiredFormat).Append(",\"environment\":");
        StrictJson.WriteString(json, environment);
        json.Append(",\"camera\":{\"position\":");
        Vector(json, camera.position, 2);
        json.Append(",\"rotation\":");
        Vector(json, camera.rotation, 1);
        json.Append(",\"fov\":");
        StrictJson.WriteNumber(json, Math.Round(camera.fov, 1));
        json.Append("},\"pieces\":[");
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            if (i > 0) json.Append(',');
            json.Append("{\"piece\":");
            StrictJson.WriteString(json, p.piece);
            json.Append(",\"position\":");
            Vector(json, p.position, 2);
            json.Append(",\"rotation\":");
            Vector(json, p.rotation, 1);
            json.Append(",\"scale\":");
            StrictJson.WriteNumber(json, Math.Round(p.scale, 2));
            if (p.anims.Count > 0)
            {
                json.Append(",\"anims\":[");
                for (int a = 0; a < p.anims.Count; a++)
                {
                    if (a > 0) json.Append(',');
                    WriteAnim(json, p.anims[a]);
                }
                json.Append(']');
            }
            json.Append('}');
        }
        json.Append("]}");
        return json.ToString();
    }

    static void WriteAnim(StringBuilder json, SceneAnim anim)
    {
        var kind = anim.Kind;
        json.Append("{\"id\":");
        StrictJson.WriteString(json, anim.id);
        json.Append(",\"params\":{");
        for (int i = 0; i < kind.parameters.Length; i++)
        {
            if (i > 0) json.Append(',');
            StrictJson.WriteString(json, kind.parameters[i].name);
            json.Append(':');
            StrictJson.WriteNumber(json, Math.Round(anim.values[i], kind.parameters[i].decimals));
        }
        json.Append("}}");
    }

    static void Vector(StringBuilder json, Vector3 v, int decimals)
    {
        json.Append('[');
        StrictJson.WriteNumber(json, Math.Round(v.x, decimals));
        json.Append(',');
        StrictJson.WriteNumber(json, Math.Round(v.y, decimals));
        json.Append(',');
        StrictJson.WriteNumber(json, Math.Round(v.z, decimals));
        json.Append(']');
    }

    /// <summary>Lo que ocupa el JSON en UTF-8, en bytes.</summary>
    public int SizeBytes => Encoding.UTF8.GetByteCount(ToJson());

    // ---------- leer ----------

    /// <summary>
    /// La escena de ese JSON, o null si no se puede leer o es de una versión más nueva. El borrador se lee sin
    /// <paramref name="strict"/>: lo que esté mal se salta. Un archivo de fuera (.matte) se lee con él: cualquier
    /// campo de más, número raro, cámara que falte o pieza mal hecha, y no se acepta.
    /// </summary>
    public static SceneDoc FromJson(string json, bool strict = false) => Read(json, strict, out _);

    /// <summary>
    /// Como <see cref="FromJson"/>; si es null porque la escena es de una versión más nueva (formato, animación
    /// o ajuste que esta no conoce), <paramref name="newer"/> dice qué.
    /// </summary>
    public static SceneDoc Read(string json, bool strict, out string newer)
    {
        newer = null;
        try
        {
            return new Reader(strict).Doc(StrictJson.Parse(json));
        }
        catch (StrictJson.Error)
        {
            return null;
        }
        catch (Reader.Newer e)
        {
            newer = e.Message;
            return null;
        }
        catch (Reader.Invalid)
        {
            return null;
        }
    }

    // Del árbol de StrictJson al documento. Estricto: cualquier cosa rara lanza Invalid. Sin ser estricto: lo
    // que está mal se salta (una pieza, una animación) o se arregla (un ajuste fuera de rango).
    sealed class Reader
    {
        public sealed class Invalid : Exception
        {
            public Invalid(string message) : base(message) { }
        }

        public sealed class Newer : Exception
        {
            public Newer(string message) : base(message) { }
        }

        readonly bool _strict;

        public Reader(bool strict) => _strict = strict;

        public SceneDoc Doc(object root)
        {
            var file = root as Dictionary<string, object> ?? throw new Invalid("no es un objeto");
            Keys(file, "format", "environment", "camera", "pieces");
            int format = file.TryGetValue("format", out var f) && f is double d && d == Math.Floor(d) ? (int)d : 0;
            if (format > CurrentFormat) throw new Newer($"formato {format}");
            if (format < 1) throw new Invalid("sin formato");

            var doc = new SceneDoc();
            if (file.TryGetValue("environment", out var environment) && environment is string e && e.Length is > 0 and <= MaxIdLength)
                doc.environment = e;
            else if (_strict) throw new Invalid("sin entorno");

            if (file.TryGetValue("camera", out var camera) && Camera(camera) is SceneCamera c) doc.camera = c;
            else if (_strict) throw new Invalid("sin cámara");

            if (file.TryGetValue("pieces", out var pieces))
            {
                var list = pieces as List<object>;
                if (list == null && _strict) throw new Invalid("pieces no es una lista");
                foreach (var item in list ?? new List<object>())
                    if (Piece(item) is ScenePiece piece) doc.pieces.Add(piece);
            }
            return doc;
        }

        SceneCamera Camera(object value)
        {
            if (value is not Dictionary<string, object> camera) return Bad<SceneCamera>("cámara");
            Keys(camera, "position", "rotation", "fov");
            if (!Vector(camera, "position", out var position) || !Vector(camera, "rotation", out var rotation) ||
                !camera.TryGetValue("fov", out var f) || f is not double fov || fov <= 0 ||
                (_strict && !InRange(position))) return Bad<SceneCamera>("cámara");
            var result = new SceneCamera { position = position, rotation = rotation, fov = (float)fov };
            result.Round();
            return result;
        }

        ScenePiece Piece(object value)
        {
            if (value is not Dictionary<string, object> piece) return Bad<ScenePiece>("pieza");
            Keys(piece, "piece", "position", "rotation", "scale", "anims");
            if (!piece.TryGetValue("piece", out var id) || id is not string name || name.Length is 0 or > MaxIdLength ||
                !Vector(piece, "position", out var position) || !Vector(piece, "rotation", out var rotation) ||
                !piece.TryGetValue("scale", out var s) || s is not double scale ||
                (_strict && !(scale > 0 && scale <= MaxScale && InRange(position)))) return Bad<ScenePiece>("pieza");

            var result = new ScenePiece { piece = name, position = position, rotation = rotation, scale = (float)scale };
            result.Round();
            if (piece.TryGetValue("anims", out var anims))
            {
                var list = anims as List<object>;
                if (_strict && (list == null || list.Count > PieceAnimations.MaxPerPiece)) throw new Invalid("animaciones");
                foreach (var item in list ?? new List<object>())
                {
                    if (result.anims.Count >= PieceAnimations.MaxPerPiece) break;
                    if (Anim(item) is SceneAnim anim) result.anims.Add(anim);
                }
            }
            return result;
        }

        SceneAnim Anim(object value)
        {
            if (value is not Dictionary<string, object> anim) return Bad<SceneAnim>("animación");
            Keys(anim, "id", "params");
            if (!anim.TryGetValue("id", out var i) || i is not string id) return Bad<SceneAnim>("animación sin id");
            var kind = PieceAnimations.Find(id);
            if (kind == null)
            {
                if (_strict) throw new Newer($"animación desconocida '{id}'");
                return null;
            }
            var result = new SceneAnim { id = id, values = new float[kind.parameters.Length] };
            for (int p = 0; p < kind.parameters.Length; p++) result.values[p] = kind.parameters[p].initial;
            if (anim.TryGetValue("params", out var ps))
            {
                if (ps is not Dictionary<string, object> parameters) return Bad<SceneAnim>("ajustes");
                foreach (var (name, raw) in parameters)
                {
                    int index = kind.IndexOf(name);
                    if (index < 0)
                    {
                        if (_strict) throw new Newer($"ajuste desconocido '{name}' en '{id}'");
                        continue;
                    }
                    var param = kind.parameters[index];
                    if (raw is not double number) return Bad<SceneAnim>($"ajuste '{name}'");
                    // En float, como se guarda: 0.2 en double es mayor que 0.2f y se rechazaría el mínimo del pulso.
                    float single = (float)number;
                    if (_strict && (single < param.min || single > param.max)) return Bad<SceneAnim>($"ajuste '{name}'");
                    result.values[index] = param.Clamp(single);
                }
            }
            else if (_strict) throw new Invalid("animación sin ajustes");
            return result;
        }

        // Estricto, un campo que no es de este formato no se acepta; sin serlo, se ignora.
        void Keys(Dictionary<string, object> obj, params string[] allowed)
        {
            if (!_strict) return;
            foreach (var key in obj.Keys)
                if (Array.IndexOf(allowed, key) < 0) throw new Invalid($"campo desconocido '{key}'");
        }

        T Bad<T>(string what) where T : class => _strict ? throw new Invalid(what) : null;

        static bool Vector(Dictionary<string, object> obj, string key, out Vector3 vector)
        {
            vector = default;
            if (!obj.TryGetValue(key, out var value) || value is not List<object> { Count: 3 } list ||
                list[0] is not double x || list[1] is not double y || list[2] is not double z) return false;
            vector = new Vector3((float)x, (float)y, (float)z);
            return float.IsFinite(vector.x) && float.IsFinite(vector.y) && float.IsFinite(vector.z);
        }

        static bool InRange(Vector3 v) =>
            Math.Abs(v.x) <= MaxCoordinate && Math.Abs(v.y) <= MaxCoordinate && Math.Abs(v.z) <= MaxCoordinate;
    }
}

public sealed class ScenePiece
{
    /// <summary>Id estable de la pieza en el catálogo, p. ej. "islands/large".</summary>
    public string piece;
    public Vector3 position;
    /// <summary>Giro en grados (Euler, como en el Inspector).</summary>
    public Vector3 rotation;
    public float scale = 1f;
    /// <summary>Animaciones del catálogo (<see cref="PieceAnimations"/>), como mucho <see cref="PieceAnimations.MaxPerPiece"/>.</summary>
    public List<SceneAnim> anims = new();

    public ScenePiece Clone()
    {
        var copy = (ScenePiece)MemberwiseClone();
        copy.anims = anims.ConvertAll(a => a.Clone());
        return copy;
    }

    /// <summary>Redondea a centímetros, décimas de grado y centésimas: el JSON queda corto y estable.</summary>
    public void Round()
    {
        position = Round(position, 100f);
        rotation = new Vector3(Angle(rotation.x), Angle(rotation.y), Angle(rotation.z));
        scale = Mathf.Round(scale * 100f) / 100f;
    }

    internal static Vector3 Round(Vector3 v, float steps) =>
        new(Mathf.Round(v.x * steps) / steps, Mathf.Round(v.y * steps) / steps, Mathf.Round(v.z * steps) / steps);

    internal static float Angle(float degrees) => Mathf.Round(Mathf.Repeat(degrees, 360f) * 10f) / 10f;
}

/// <summary>
/// La cámara del fondo: desde dónde se ve la escena y con qué campo de visión (vertical, en grados). La
/// de siempre es la de los fondos: en el origen, mirando hacia +z, con 40°.
/// </summary>
public sealed class SceneCamera
{
    public const float DefaultFov = 40f, MinFov = 15f, MaxFov = 90f;

    public Vector3 position;
    /// <summary>Giro en grados (Euler).</summary>
    public Vector3 rotation;
    public float fov = DefaultFov;

    public SceneCamera Clone() => (SceneCamera)MemberwiseClone();

    public void Round()
    {
        position = ScenePiece.Round(position, 100f);
        rotation = new Vector3(ScenePiece.Angle(rotation.x), ScenePiece.Angle(rotation.y), ScenePiece.Angle(rotation.z));
        fov = Mathf.Round(Mathf.Clamp(fov, MinFov, MaxFov) * 10f) / 10f;
    }
}
