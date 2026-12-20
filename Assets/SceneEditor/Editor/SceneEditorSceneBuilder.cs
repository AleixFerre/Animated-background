using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/SceneEditor.unity, the in-app scene editor (SceneEditorController), and its
// piece catalog. The scene is the empty stage: the Floating Islands sky and light with the camera that
// feeds the virtual camera. The pieces come from the Floating Islands scene: islands with their trees,
// waterfalls and float, clouds without their drift and the sun, plus pines and bushes from Art/Trees.
// Build Floating Islands Scene first. Rebuilding overwrites the catalog; ids must never change, saved
// scenes refer to pieces by id.
public static class SceneEditorSceneBuilder
{
    const string Root = "Assets/SceneEditor";
    const string ScenePath = "Assets/Scenes/SceneEditor.unity";
    const string CatalogPath = Root + "/Catalog/PieceCatalog.asset";
    const string PiecesFolder = Root + "/Catalog/Pieces";
    const string Islands = "Assets/FloatingIslands";
    const string IslandsScenePath = "Assets/Scenes/FloatingIslands.unity";

    // Same camera as Floating Islands: at the origin looking down +z, so the sky's horizon is mid-frame.
    const float FieldOfView = 40f;

    [MenuItem("Tools/Animated Background/Build Scene Editor Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        var catalog = BuildCatalog();
        SceneEditorStrings.Ensure();

        // ---------- rendering & light (as in Floating Islands) ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = OutputCamera(rendering, Vector3.zero, Vector3.zero, FieldOfView, Hex("#f8c9a6"));
        GlobalVolume(rendering, AssetDatabase.LoadAssetAtPath<VolumeProfile>(Islands + "/Settings/FloatingIslandsVolume.asset"));
        var sun = DirectionalLight(rendering, "Sunlight", Hex("#ffe4c8"), 0.95f, new Vector3(38f, -50f, 0f), shadows: true);
        sun.shadowStrength = 1f;
        rendering.gameObject.AddComponent<SceneShadowSettings>();
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#c8c8e0");
        RenderSettings.ambientEquatorColor = Hex("#d4bcb4");
        RenderSettings.ambientGroundColor = Hex("#a8909e");
        RenderSettings.fog = false;
        DynamicGI.UpdateEnvironment();

        // ---------- sky ----------
        var sky = Group("Sky");
        var dome = AssetDatabase.LoadAssetAtPath<Material>(Islands + "/Placeholders/Materials/PH_SkyDome.mat");
        Primitive(PrimitiveType.Sphere, "SkyDome", sky, dome, Vector3.zero, Vector3.zero, Vector3.one * 2000f);

        PreviewCanvas();
        var preview = (RectTransform)GameObject.Find("Preview Canvas/Preview").transform;

        var editor = new GameObject("Scene Editor").AddComponent<SceneEditorController>();
        Set(editor, "catalog", catalog);
        Set(editor, "viewCamera", camera);
        Set(editor, "preview", preview);

        SaveScene(scene, ScenePath);
        KeepLastInBuildList(ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // SceneSwitcher counts every build scene but the last one as a background.
    static void KeepLastInBuildList(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        var editor = scenes.First(s => s.path == path);
        scenes.Remove(editor);
        scenes.Add(editor);
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ---------- catalog ----------

    static PieceCatalog BuildCatalog()
    {
        EnsureFolder(PiecesFolder);
        var islands = EditorSceneManager.OpenScene(IslandsScenePath, OpenSceneMode.Additive);
        try
        {
            GameObject FromIslands(string path, string name, bool keepMotion)
            {
                // "Root/Child": a root object of the scene, then the path inside it.
                var split = path.Split('/', 2);
                var source = islands.GetRootGameObjects().Where(r => r.name == split[0]).Select(r => r.transform.Find(split[1]))
                    .FirstOrDefault(t => t != null) ?? throw new System.Exception($"'{path}' not found in {IslandsScenePath}: build it first.");
                var copy = Object.Instantiate(source.gameObject);
                copy.name = name;
                copy.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                // The editor places every piece; only the islands keep their own slow float.
                if (!keepMotion) Object.DestroyImmediate(copy.GetComponent<IslandsCloudDrift>());
                var prefab = PrefabUtility.SaveAsPrefabAsset(copy, $"{PiecesFolder}/{name}.prefab");
                Object.DestroyImmediate(copy);
                return prefab;
            }

            GameObject Tree(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Islands}/Art/Trees/{name}.fbx");

            var catalog = AssetDatabase.LoadAssetAtPath<PieceCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<PieceCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            // Ids are forever: add new pieces, never rename or remove one.
            catalog.pieces = new[]
            {
                Piece("islands/large", "Large island", FromIslands("Islands/Island_Big", "Island_Large", true), 70f),
                Piece("islands/medium", "Medium island", FromIslands("Islands/Island_Right", "Island_Medium", true), 90f),
                Piece("islands/small", "Small island", FromIslands("Islands/Island_Top", "Island_Small", true), 120f),
                Piece("trees/pine-1", "Pine 1", Tree("Pine_1"), 40f, 6.8f),
                Piece("trees/pine-2", "Pine 2", Tree("Pine_2"), 40f, 6.8f),
                Piece("trees/pine-3", "Pine 3", Tree("Pine_3"), 40f, 6.8f),
                Piece("trees/bush-round", "Round bush", Tree("Bush_Round"), 30f, 2.5f),
                Piece("trees/bush-flowers", "Flowering bush", Tree("Bush_Flowers"), 30f, 2.5f),
                Piece("sky/cloud-long", "Long cloud", FromIslands("Clouds/Cloud_FarHigh", "Cloud_Long", false), 360f),
                Piece("sky/cloud-puffy", "Puffy cloud", FromIslands("Clouds/Cloud_FarRight", "Cloud_Puffy", false), 300f),
                Piece("sky/sun", "Sun", FromIslands("Sky/Sun", "Sun", false), 650f),
            };
            foreach (var piece in catalog.pieces)
                if (piece.prefab == null) throw new System.Exception($"Piece '{piece.id}' has no prefab.");
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }
        finally
        {
            EditorSceneManager.CloseScene(islands, true);
        }
    }

    static PieceCatalog.Piece Piece(string id, string name, GameObject prefab, float distance, float scale = 1f) =>
        new() { id = id, name = name, prefab = prefab, distance = distance, scale = scale };
}
