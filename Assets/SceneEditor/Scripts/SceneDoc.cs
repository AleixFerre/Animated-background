using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Una escena hecha en el editor (<see cref="SceneEditorController"/>): solo datos. Cada pieza es el id de
/// una pieza del catálogo (<see cref="PieceCatalog"/>) con su posición, giro y tamaño, y la cámara del
/// fondo (<see cref="SceneCamera"/>: posición, giro y campo de visión); nada de mallas, texturas ni código. Se guarda como JSON (el scene.json del paquete .matte, <see cref="MattePackage"/>), con los números
/// redondeados y los vectores como listas:
///   {"format":1,"environment":"env/sunset","camera":{"position":[0.0,0.0,0.0],"rotation":[0.0,0.0,0.0],"fov":40.0},
///    "pieces":[{"piece":"islands/large","position":[-20.0,-4.0,70.0],"rotation":[0.0,15.0,0.0],"scale":1.0}]}
///
/// El JSON tiene un tope de <see cref="MaxBytes"/>: es lo que llena la barra de capacidad del editor.
/// </summary>
public sealed class SceneDoc
{
    public const int CurrentFormat = 1;
    public const int MaxBytes = 64 * 1024;
    public const int MaxPieces = 300;
    // Topes de un archivo de fuera: más lejos o más grande no tiene sentido en un fondo.
    public const double MaxCoordinate = 100000, MaxScale = 1000;
    // Los entornos (cielo y luz) que hay en esta versión; uno que no esté es de una versión más nueva.
    public static readonly string[] KnownEnvironments = { "env/sunset" };

    public int format = CurrentFormat;
    public string environment = "env/sunset";
    public SceneCamera camera = new();
    public List<ScenePiece> pieces = new();

    public string ToJson() => JsonUtility.ToJson(new FileDoc
    {
        format = format,
        environment = environment,
        camera = new FileCamera
        {
            position = Numbers(camera.position, 2),
            rotation = Numbers(camera.rotation, 1),
            fov = Math.Round(camera.fov, 1),
        },
        pieces = pieces.ConvertAll(p => new FilePiece
        {
            piece = p.piece,
            position = Numbers(p.position, 2),
            rotation = Numbers(p.rotation, 1),
            scale = Math.Round(p.scale, 2),
        }),
    });

    /// <summary>Lo que ocupa el JSON en UTF-8, en bytes.</summary>
    public int SizeBytes => Encoding.UTF8.GetByteCount(ToJson());

    /// <summary>
    /// La escena de ese JSON, o null si no se puede leer o es de un formato más nuevo. El borrador se lee sin
    /// <paramref name="strict"/>: lo que esté mal se salta. Un archivo de fuera (.matte) se lee con él: cualquier
    /// número raro, cámara que falte o pieza mal hecha, y no se acepta.
    /// </summary>
    public static SceneDoc FromJson(string json, bool strict = false)
    {
        try
        {
            var file = JsonUtility.FromJson<FileDoc>(json);
            if (file == null || file.format < 1 || file.format > CurrentFormat) return null;
            if (strict && (file.camera == null || string.IsNullOrEmpty(file.environment))) return null;
            var doc = new SceneDoc { format = file.format, environment = file.environment };
            // Sin cámara (o con números raros), la de siempre.
            if (file.camera != null && Finite(file.camera.position) && Finite(file.camera.rotation) &&
                !double.IsNaN(file.camera.fov) && !double.IsInfinity(file.camera.fov) && file.camera.fov > 0 &&
                (!strict || InRange(file.camera.position)))
            {
                doc.camera = new SceneCamera
                {
                    position = Vector(file.camera.position),
                    rotation = Vector(file.camera.rotation),
                    fov = (float)file.camera.fov,
                };
                doc.camera.Round();
            }
            else if (strict) return null;
            foreach (var p in file.pieces ?? new List<FilePiece>())
            {
                bool valid = p != null && !string.IsNullOrEmpty(p.piece) && Finite(p.position) && Finite(p.rotation) &&
                             !double.IsNaN(p.scale) && !double.IsInfinity(p.scale);
                if (strict && !(valid && p.scale > 0 && p.scale <= MaxScale && InRange(p.position))) return null;
                if (!valid) continue;
                var piece = new ScenePiece
                {
                    piece = p.piece,
                    position = Vector(p.position),
                    rotation = Vector(p.rotation),
                    scale = (float)p.scale,
                };
                piece.Round();
                doc.pieces.Add(piece);
            }
            return doc;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // Los floats salen en el JSON con toda su cola (6.800000190734863); los double redondeados, no.
    static double[] Numbers(Vector3 v, int decimals) =>
        new[] { Math.Round(v.x, decimals), Math.Round(v.y, decimals), Math.Round(v.z, decimals) };

    static bool InRange(double[] v) => Array.TrueForAll(v, x => Math.Abs(x) <= MaxCoordinate);

    static bool Finite(double[] v) => v is { Length: 3 } && Array.TrueForAll(v, x => !double.IsNaN(x) && !double.IsInfinity(x));

    static Vector3 Vector(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);

    // Lo que va en el archivo.
    [Serializable]
    sealed class FileDoc
    {
        public int format;
        public string environment;
        public FileCamera camera;
        public List<FilePiece> pieces = new();
    }

    [Serializable]
    sealed class FileCamera
    {
        public double[] position;
        public double[] rotation;
        public double fov;
    }

    [Serializable]
    sealed class FilePiece
    {
        public string piece;
        public double[] position;
        public double[] rotation;
        public double scale;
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

    public ScenePiece Clone() => (ScenePiece)MemberwiseClone();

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
