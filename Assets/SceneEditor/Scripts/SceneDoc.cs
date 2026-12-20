using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Una escena hecha en el editor (<see cref="SceneEditorController"/>): solo datos. Cada pieza es el id de
/// una pieza del catálogo (<see cref="PieceCatalog"/>) con su posición, giro y tamaño; nada de mallas,
/// texturas ni código. Se guarda como JSON (el futuro scene.json del paquete .matte), con los números
/// redondeados y los vectores como listas:
///   {"format":1,"environment":"env/sunset","pieces":[{"piece":"islands/large","position":[-20.0,-4.0,70.0],
///    "rotation":[0.0,15.0,0.0],"scale":1.0}]}
///
/// El JSON tiene un tope de <see cref="MaxBytes"/>: es lo que llena la barra de capacidad del editor.
/// </summary>
public sealed class SceneDoc
{
    public const int CurrentFormat = 1;
    public const int MaxBytes = 64 * 1024;
    public const int MaxPieces = 300;

    public int format = CurrentFormat;
    public string environment = "env/sunset";
    public List<ScenePiece> pieces = new();

    public string ToJson() => JsonUtility.ToJson(new FileDoc
    {
        format = format,
        environment = environment,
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

    /// <summary>La escena de ese JSON, o null si no se puede leer o es de un formato más nuevo.</summary>
    public static SceneDoc FromJson(string json)
    {
        try
        {
            var file = JsonUtility.FromJson<FileDoc>(json);
            if (file == null || file.format < 1 || file.format > CurrentFormat) return null;
            var doc = new SceneDoc { format = file.format, environment = file.environment };
            foreach (var p in file.pieces ?? new List<FilePiece>())
            {
                if (p == null || string.IsNullOrEmpty(p.piece) || !Finite(p.position) || !Finite(p.rotation) ||
                    double.IsNaN(p.scale) || double.IsInfinity(p.scale)) continue;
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

    static bool Finite(double[] v) => v is { Length: 3 } && Array.TrueForAll(v, x => !double.IsNaN(x) && !double.IsInfinity(x));

    static Vector3 Vector(double[] v) => new((float)v[0], (float)v[1], (float)v[2]);

    // Lo que va en el archivo.
    [Serializable]
    sealed class FileDoc
    {
        public int format;
        public string environment;
        public List<FilePiece> pieces = new();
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

    static Vector3 Round(Vector3 v, float steps) =>
        new(Mathf.Round(v.x * steps) / steps, Mathf.Round(v.y * steps) / steps, Mathf.Round(v.z * steps) / steps);

    static float Angle(float degrees) => Mathf.Round(Mathf.Repeat(degrees, 360f) * 10f) / 10f;
}
