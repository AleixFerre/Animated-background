using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Pone en NVIDIA Broadcast la "Sustitución de fondo" por verde puro, que es lo que quita
/// <see cref="PersonCompositor"/>. Broadcast solo acepta la ruta de una imagen, así que el programa
/// la escribe él mismo (green-screen.png en Application.persistentDataPath) y se la da a través del
/// servidor local de Broadcast (get_broadcast_state y set_effects, como <see cref="BroadcastCameras"/>).
/// Si ya la tiene puesta no cambia nada.
/// </summary>
public static class BroadcastGreenScreen
{
    // El color exacto que quita el shader (Resources/PersonComposite.shader). Al ser de un solo
    // color, basta una imagen de 1×1: Broadcast la estira al tamaño de la cámara.
    static readonly Color32 Green = new(0, 255, 0, 255);
    const int Size = 1;
    const string FileName = "green-screen.png";

    [Serializable] class Replace { public bool enabled; public string imagePath; }
    [Serializable] class CameraState { public Replace background_replace; }
    [Serializable] class StateResult { public CameraState structuredContent; public bool isError; }
    [Serializable] class StateResponse { public StateResult result; }
    [Serializable] class SetState { public bool success; }
    [Serializable] class SetResult { public SetState structuredContent; public bool isError; }
    [Serializable] class SetResponse { public SetResult result; }

    /// <summary>Ruta absoluta de la imagen verde (la crea si no está o no es la buena).</summary>
    public static string WriteImage()
    {
        string path = Path.GetFullPath(Path.Combine(Application.persistentDataPath, FileName));
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var pixels = new Color32[Size * Size];
        Array.Fill(pixels, Green);
        texture.SetPixels32(pixels);
        byte[] png = texture.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(texture);

        if (!File.Exists(path) || !png.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, png);
        }
        return path;
    }

    /// <summary>
    /// Deja la sustitución de fondo de Broadcast en la imagen verde. `done` recibe true si ya estaba
    /// o se ha podido poner, y false si Broadcast no responde o no la acepta.
    /// </summary>
    public static void Apply(Action<bool> done)
    {
        string path;
        try { path = WriteImage(); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning($"BroadcastGreenScreen: no se ha podido escribir la imagen verde ({e.Message}).");
            done(false);
            return;
        }

        BroadcastCameras.Call("get_broadcast_state", "{\"effectType\":\"camera\"}", 5, text =>
        {
            var state = BroadcastCameras.Parse<StateResponse>(text)?.result;
            if (state == null || state.isError) { done(false); return; }
            var replace = state.structuredContent?.background_replace;
            if (replace != null && replace.enabled && SamePath(replace.imagePath, path)) { done(true); return; }

            string arguments = "{\"effects\":[{\"effectId\":\"background_replace\",\"enabled\":true," +
                               "\"params\":{\"imagePath\":\"" + BroadcastCameras.Escape(path) + "\"}}]}";
            BroadcastCameras.Call("set_effects", arguments, 20, setText =>
            {
                var result = BroadcastCameras.Parse<SetResponse>(setText)?.result;
                bool ok = result != null && !result.isError && result.structuredContent != null && result.structuredContent.success;
                if (!ok) Debug.Log("BroadcastGreenScreen: NVIDIA Broadcast no ha aceptado el fondo verde.");
                done(ok);
            });
        });
    }

    static bool SamePath(string a, string b)
    {
        if (string.IsNullOrEmpty(a)) return false;
        try { return string.Equals(Path.GetFullPath(a), b, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { return false; }
    }
}
