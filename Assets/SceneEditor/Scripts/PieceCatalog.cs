using System;
using UnityEngine;

/// <summary>
/// Las piezas que se pueden poner en una escena del editor (<see cref="SceneEditorController"/>). Una escena
/// solo guarda el <see cref="Piece.id"/> de cada pieza, así que un id no se cambia ni se borra nunca: las
/// escenas que ya lo usan dejarían de abrirse.
///
/// El catálogo lo hace Tools › Animated Background › Build Scene Editor Scene
/// (SceneEditor/Editor/SceneEditorSceneBuilder.cs).
/// </summary>
public sealed class PieceCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Piece
    {
        [Tooltip("Id estable, p. ej. \"islands/large\". No se cambia nunca.")]
        public string id;
        [Tooltip("Nombre en inglés. La traducción es la clave \"piece.<id>\" de la tabla UI.")]
        public string name;
        public GameObject prefab;
        [Tooltip("A cuántos metros de la cámara aparece al añadirla (en el centro de la imagen).")]
        public float distance = 60f;
        public float scale = 1f;
        public Vector3 rotation;
    }

    [Tooltip("Orden de las categorías en el panel. La categoría de una pieza es el principio de su id (\"islands\" en \"islands/large\").")]
    public string[] categories = Array.Empty<string>();

    public Piece[] pieces = Array.Empty<Piece>();

    public Piece Find(string id) => Array.Find(pieces, p => p.id == id);

    /// <summary>La categoría de la pieza: lo que va antes de la barra en su id.</summary>
    public static string Category(Piece piece)
    {
        int slash = piece.id.IndexOf('/');
        return slash > 0 ? piece.id.Substring(0, slash) : piece.id;
    }

    /// <summary>Nombre de la categoría para enseñar, en el idioma elegido (clave "category.&lt;categoría&gt;").</summary>
    public static string CategoryName(string category) =>
        UiText.TryGet("category." + category, out var text) ? text : category;

    /// <summary>Nombre para enseñar, en el idioma elegido.</summary>
    public static string DisplayName(Piece piece) =>
        UiText.TryGet("piece." + piece.id, out var text) ? text : piece.name;
}
