using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Miniaturas del menú (<see cref="ControlMenu"/>): en Play, carga cada escena del build, espera a
/// que se asiente y guarda la imagen que sale (sin persona) a 320×180 en
/// Resources/Thumbnails/&lt;escena&gt;.png. Se lanza desde Tools › Animated Background › Hacer
/// miniaturas de las escenas con Play en marcha y tarda unos segundos por escena.
/// </summary>
// Estado de una tanda en curso; Finish lo deja a cero.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class SceneThumbnails : AssetPostprocessor
{
    public const string Folder = "Assets/Shared/Resources/Thumbnails";
    const string OutputTexturePath = "Assets/RenderTextures/SpoutBackground.renderTexture";
    const int Width = 320, Height = 180;
    const double SettleSeconds = 4.0;

    static int _next = -1;
    static double _captureAt;
    static bool _wasVisible;

    /// <summary>Para quien lo lance por script: "running" mientras hace las miniaturas, luego "idle".</summary>
    public static string Status => _next >= 0 ? "running" : "idle";

    [MenuItem("Tools/Animated Background/Hacer miniaturas de las escenas")]
    public static void Make()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("SceneThumbnails: entra en Play primero.");
        if (_next >= 0) return;
        Directory.CreateDirectory(Folder);
        _wasVisible = PersonCompositor.Visible;
        PersonCompositor.Visible = false;
        _next = 0;
        LoadNext();
        EditorApplication.update += Step;
        EditorApplication.playModeStateChanged += Abort;
    }

    static void LoadNext()
    {
        SceneManager.LoadScene(_next, LoadSceneMode.Single);
        _captureAt = EditorApplication.timeSinceStartup + SettleSeconds;
    }

    static void Step()
    {
        if (EditorApplication.timeSinceStartup < _captureAt) return;
        Capture(SceneUtility.GetScenePathByBuildIndex(_next));
        _next++;
        if (_next < SceneManager.sceneCountInBuildSettings) { LoadNext(); return; }
        Finish();
        AssetDatabase.Refresh();
        Debug.Log($"SceneThumbnails: {SceneManager.sceneCountInBuildSettings} miniaturas en {Folder}");
    }

    static void Abort(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) Finish();
    }

    static void Finish()
    {
        EditorApplication.update -= Step;
        EditorApplication.playModeStateChanged -= Abort;
        if (_next >= 0) PersonCompositor.Visible = _wasVisible;
        _next = -1;
    }

    // La textura de salida guarda bytes sRGB listos para enseñar (como los lee VirtualCamera).
    static void Capture(string scenePath)
    {
        var output = AssetDatabase.LoadAssetAtPath<RenderTexture>(OutputTexturePath);
        var request = AsyncGPUReadback.Request(output, 0, TextureFormat.RGBA32);
        request.WaitForCompletion();
        if (request.hasError) throw new InvalidOperationException("SceneThumbnails: no se pudo leer la imagen.");

        var source = request.GetData<Color32>();
        int stepX = output.width / Width, stepY = output.height / Height, samples = stepX * stepY;
        var pixels = new Color32[Width * Height];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int r = 0, g = 0, b = 0;
            for (int dy = 0; dy < stepY; dy++)
            for (int dx = 0; dx < stepX; dx++)
            {
                var c = source[(y * stepY + dy) * output.width + x * stepX + dx];
                r += c.r; g += c.g; b += c.b;
            }
            pixels[y * Width + x] = new Color32((byte)(r / samples), (byte)(g / samples), (byte)(b / samples), 255);
        }

        var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        File.WriteAllBytes(Path.Combine(Folder, Path.GetFileNameWithoutExtension(scenePath) + ".png"), texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder + "/", StringComparison.Ordinal)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.wrapMode = TextureWrapMode.Clamp;
    }
}
