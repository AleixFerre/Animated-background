using System;
using System.IO;
using System.Linq;
using Klak.Spout;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Shared helpers for the editor scripts that build each animated-background scene.
// Every scene follows the same contract: a camera renders into the 1280x720
// SpoutBackground RenderTexture, a SpoutSender named "UnityBackground" sends it to OBS,
// and a screen-space canvas previews it in the window. Scene content is organised in
// "slots": a GameObject that will hold the real asset, with a child named "Placeholder"
// that holds the primitives standing in for it until then.
public static class BackgroundSceneKit
{
    public const string SpoutName = "UnityBackground";
    public const string SpoutTexturePath = "Assets/RenderTextures/SpoutBackground.renderTexture";
    public const string AdditiveShaderName = "AnimatedBackground/AdditiveUnlit";
    const string SpoutResourcesGuid = "f449ebbe2051c2e4d993eaa773a410de";

    // ---------- scene ----------

    // Opens a fresh empty scene. Refuses (returns false) if an open scene has unsaved
    // changes, so a builder never throws away someone's work.
    public static bool NewScene(out Scene scene)
    {
        scene = default;
        for (var i = 0; i < SceneManager.sceneCount; i++)
        {
            if (!SceneManager.GetSceneAt(i).isDirty) continue;
            Debug.LogError($"Scene '{SceneManager.GetSceneAt(i).name}' has unsaved changes: save or discard them, then build again.");
            return false;
        }
        scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        return true;
    }

    public static void SaveScene(Scene scene, string path)
    {
        EnsureFolder(Path.GetDirectoryName(path));
        EditorSceneManager.SaveScene(scene, path);
        AddToBuildSettings(path);
        AssetDatabase.SaveAssets();
    }

    public static void AddToBuildSettings(string scenePath)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == scenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ---------- hierarchy ----------

    public static Transform Group(string name, Transform parent = null, Vector3 position = default)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        return go.transform;
    }

    // A slot for a real asset. Returns the slot; `placeholder` is its "Placeholder" child,
    // where the primitives go. Components that must survive the asset swap go on the slot.
    public static Transform Slot(string name, Transform parent, out Transform placeholder, Vector3 position = default)
    {
        var slot = Group(name, parent, position);
        placeholder = Group("Placeholder", slot);
        return slot;
    }

    public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Material material,
        Vector3 position, Vector3 euler, Vector3 scale, bool castShadows = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        renderer.receiveShadows = castShadows;
        return go;
    }

    // ---------- rendering rig ----------

    // Camera that renders into the Spout texture and sends it as "UnityBackground".
    // The output itself needs no MSAA: Supersampler renders at 2x with MSAA and averages it down.
    const int SpoutMsaa = 1;

    public static Camera SpoutCamera(Transform parent, Vector3 position, Vector3 euler, float fieldOfView,
        Color background, bool postProcessing = true, float farClip = 1500f)
    {
        var go = new GameObject("Main Camera") { tag = "MainCamera" };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localEulerAngles = euler;

        var texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(SpoutTexturePath);
        if (texture.antiAliasing != SpoutMsaa)
        {
            texture.Release();
            texture.antiAliasing = SpoutMsaa;
            EditorUtility.SetDirty(texture);
            AssetDatabase.SaveAssetIfDirty(texture);
        }
        var camera = go.AddComponent<Camera>();
        camera.fieldOfView = fieldOfView;
        camera.nearClipPlane = 0.3f;
        camera.farClipPlane = farClip;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = background;
        camera.targetTexture = texture;
        camera.depth = 0f;

        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = postProcessing;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        var sender = go.AddComponent<SpoutSender>();
        sender.SetResources(AssetDatabase.LoadAssetAtPath<SpoutResources>(AssetDatabase.GUIDToAssetPath(SpoutResourcesGuid)));
        sender.spoutName = SpoutName;
        sender.captureMethod = CaptureMethod.Texture;
        sender.sourceTexture = texture;

        // 2x supersampling with 4x MSAA, averaged down into the Spout texture: smooth edges and
        // no shimmering on sub-pixel detail (foliage, thin branches) at 1280x720.
        var supersampler = go.AddComponent<Supersampler>();
        Set(supersampler, "output", texture);
        return camera;
    }

    // Shows the Spout texture in the player window, letterboxed to 16:9.
    public static void PreviewCanvas()
    {
        var canvasGo = new GameObject("Preview Canvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGo.AddComponent<CanvasScaler>();

        var previewGo = new GameObject("Preview", typeof(RectTransform));
        previewGo.transform.SetParent(canvasGo.transform, false);
        var rect = (RectTransform)previewGo.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;
        var image = previewGo.AddComponent<RawImage>();
        image.texture = AssetDatabase.LoadAssetAtPath<RenderTexture>(SpoutTexturePath);
        var fitter = previewGo.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = 16f / 9f;
    }

    // Recreates a VolumeProfile asset; `configure` adds and overrides its components.
    public static VolumeProfile VolumeProfileAsset(string path, Action<VolumeProfile> configure)
    {
        EnsureFolder(Path.GetDirectoryName(path));
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        configure(profile);
        foreach (var component in profile.components)
        {
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
        }
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    public static Volume GlobalVolume(Transform parent, VolumeProfile profile)
    {
        var go = new GameObject("Post Volume");
        go.transform.SetParent(parent, false);
        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
        return volume;
    }

    // Common look: soft bloom for anything bright, light vignette. Also cancels what the
    // URP asset's default volume (SampleSceneProfile) adds to every scene: Neutral
    // tonemapping greys out the design's colors, and motion blur smears the slow drift.
    public static void DefaultPost(VolumeProfile profile, float bloomThreshold = 0.8f, float bloomIntensity = 1f, float vignette = 0.25f)
    {
        profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.None);
        profile.Add<MotionBlur>(true).intensity.Override(0f);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(bloomThreshold);
        bloom.intensity.Override(bloomIntensity);
        bloom.scatter.Override(0.75f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(vignette);
        vig.smoothness.Override(0.5f);
    }

    public static Light DirectionalLight(Transform parent, string name, Color color, float intensity, Vector3 euler, bool shadows = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localEulerAngles = euler;
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        return light;
    }

    public static Light PointLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range,
        bool shadows = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        return light;
    }

    // ---------- materials ----------

    // URP Unlit, opaque. bothFaces for things seen from inside (sky domes).
    public static Material UnlitMaterial(string path, Color color, Texture texture = null, bool bothFaces = false)
    {
        var material = LoadOrCreateMaterial(path, "Universal Render Pipeline/Unlit");
        material.SetColor("_BaseColor", color);
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Surface", 0f);
        material.SetFloat("_Cull", bothFaces ? 0f : 2f);
        return Finish(material);
    }

    // URP Unlit, alpha blended (fog sheets, glass, light shafts that should darken nothing).
    public static Material TransparentUnlitMaterial(string path, Color color, Texture texture = null, bool bothFaces = true)
    {
        var material = LoadOrCreateMaterial(path, "Universal Render Pipeline/Unlit");
        material.SetColor("_BaseColor", color);
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_Cull", bothFaces ? 0f : 2f);
        return Finish(material);
    }

    // URP Lit. emission > 0 makes it glow (and feed bloom) with emissionColor * emission.
    public static Material LitMaterial(string path, Color color, float smoothness = 0.2f, float metallic = 0f,
        Color emissionColor = default, float emission = 0f, Texture texture = null)
    {
        var material = LoadOrCreateMaterial(path, "Universal Render Pipeline/Lit");
        material.SetColor("_BaseColor", color);
        material.SetTexture("_BaseMap", texture);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", metallic);
        if (emission > 0f)
        {
            material.SetColor("_EmissionColor", emissionColor * emission);
            material.EnableKeyword("_EMISSION");
            // URP 17's SetMaterialKeywords keeps _EMISSION only with this flag set.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        }
        else
        {
            material.SetColor("_EmissionColor", Color.black);
            material.DisableKeyword("_EMISSION");
        }
        return Finish(material);
    }

    // Additive glow (AnimatedBackground/AdditiveUnlit): never darkens, ignores draw order.
    // Use an HDR color (components > 1) to make it bloom. Also works for particles.
    public static Material AdditiveMaterial(string path, Texture texture, Color color)
    {
        var material = LoadOrCreateMaterial(path, AdditiveShaderName);
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(material);
        return material;
    }

    public static Material ShaderMaterial(string path, string shaderName)
    {
        var material = LoadOrCreateMaterial(path, shaderName);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material LoadOrCreateMaterial(string path, string shaderName)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null) throw new Exception($"Shader '{shaderName}' not found.");
        EnsureFolder(Path.GetDirectoryName(path));
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        else if (material.shader != shader)
        {
            material.shader = shader;
        }
        return material;
    }

    static Material Finish(Material material)
    {
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- textures ----------

    // Writes the texture as a PNG asset (sRGB) and returns the imported asset.
    public static Texture2D SaveTexture(string path, Texture2D texture, bool mipmaps = true,
        TextureWrapMode wrap = TextureWrapMode.Clamp, bool sRGB = true)
    {
        EnsureFolder(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = sRGB;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = mipmaps;
        importer.wrapMode = wrap;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // Vertical gradient (v = 0 at the bottom). Stops are (position 0..1, "#rrggbb" or "#rrggbbaa").
    public static Texture2D VerticalGradient(int width, int height, params (float t, string hex)[] stops)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        for (var y = 0; y < height; y++)
        {
            var color = Sample(stops, height == 1 ? 0f : y / (float)(height - 1));
            for (var x = 0; x < width; x++) texture.SetPixel(x, y, color);
        }
        texture.Apply();
        return texture;
    }

    // Soft round dot: white, alpha falls off like a gaussian. Good for stars, fireflies, bubbles' glow.
    public static Texture2D SoftDot(int size = 32, float sigma = 0.22f)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var u = (x + 0.5f) / size * 2f - 1f;
            var v = (y + 0.5f) / size * 2f - 1f;
            var r2 = u * u + v * v;
            var a = Mathf.Exp(-r2 / (2f * sigma * sigma));
            if (r2 >= 1f) a = 0f;
            texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        texture.Apply();
        return texture;
    }

    // Any texture from a function (u, v in 0..1, v = 0 at the bottom) -> color.
    public static Texture2D Procedural(int width, int height, Func<float, float, Color> pixel)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            texture.SetPixel(x, y, pixel((x + 0.5f) / width, (y + 0.5f) / height));
        texture.Apply();
        return texture;
    }

    public static Color Sample((float t, string hex)[] stops, float t)
    {
        if (t <= stops[0].t) return Hex(stops[0].hex);
        for (var i = 1; i < stops.Length; i++)
        {
            if (t > stops[i].t) continue;
            var k = Mathf.InverseLerp(stops[i - 1].t, stops[i].t, t);
            return Color.Lerp(Hex(stops[i - 1].hex), Hex(stops[i].hex), k);
        }
        return Hex(stops[^1].hex);
    }

    // ---------- misc ----------

    public static Color Hex(string hex, float intensity = 1f)
    {
        if (!ColorUtility.TryParseHtmlString(hex, out var color)) throw new ArgumentException($"Bad color '{hex}'");
        return new Color(color.r * intensity, color.g * intensity, color.b * intensity, color.a);
    }

    // Sets a [SerializeField] (private or public) on a component or asset by name.
    public static void Set(Object target, string field, object value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name} has no serialized field '{field}'");
        switch (value)
        {
            case float f: p.floatValue = f; break;
            case int i when p.propertyType == SerializedPropertyType.Float: p.floatValue = i; break;
            case int i: p.intValue = i; break;
            case bool b: p.boolValue = b; break;
            case string s: p.stringValue = s; break;
            case Color c: p.colorValue = c; break;
            case Vector2 v2: p.vector2Value = v2; break;
            case Vector3 v3: p.vector3Value = v3; break;
            case LayerMask m: p.intValue = m.value; break;
            case Object o: p.objectReferenceValue = o; break;
            case null: p.objectReferenceValue = null; break;
            case Enum e: p.enumValueIndex = Convert.ToInt32(e); break;
            default: throw new ArgumentException($"Unsupported value type {value.GetType().Name} for '{field}'");
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void EnsureFolder(string path)
    {
        path = path.Replace('\\', '/');
        if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
        var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
