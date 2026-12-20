using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Pone en NVIDIA Broadcast la "Sustitución de fondo" por verde puro, que es lo que quita
/// <see cref="PersonCompositor"/>. Broadcast solo acepta la ruta de una imagen: va incluida en la
/// build (Assets/StreamingAssets/green-screen.png, 16×9 de verde 0,255,0: Broadcast la estira; tiene que ser 16:9, con 1×1 no recorta) y se
/// la da a través del servidor local de Broadcast (get_broadcast_state y set_effects, como
/// <see cref="BroadcastCameras"/>). Si ya la tiene puesta no cambia nada.
/// </summary>
public static class BroadcastGreenScreen
{
    const string FileName = "green-screen.png";

    [Serializable] class Replace { public bool enabled; public string imagePath; }
    [Serializable] class CameraState { public Replace background_replace; }
    [Serializable] class StateResult { public CameraState structuredContent; public bool isError; }
    [Serializable] class StateResponse { public StateResult result; }
    [Serializable] class SetState { public bool success; }
    [Serializable] class SetResult { public SetState structuredContent; public bool isError; }
    [Serializable] class SetResponse { public SetResult result; }

    /// <summary>Ruta absoluta de la imagen verde que viene con el programa.</summary>
    public static string ImagePath => Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, FileName));

    /// <summary>
    /// Deja la sustitución de fondo de Broadcast en la imagen verde. `done` recibe true si ya estaba
    /// o se ha podido poner, y false si falta la imagen o Broadcast no responde o no la acepta.
    /// </summary>
    public static void Apply(Action<bool> done)
    {
        string path = ImagePath;
        if (!File.Exists(path))
        {
            Debug.LogWarning($"BroadcastGreenScreen: falta la imagen verde ({path}).");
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
