using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/SceneEditor.unity, the in-app scene editor (SceneEditorController), and its
// piece catalog. The scene is the empty stage: the Floating Islands sky and light with the camera that
// feeds the virtual camera. The pieces are copies of objects from the six background scenes (islands with
// their trees, waterfalls and float, firs, ferns, towers, corals, a lamp...) without the scripts that move
// them across their scene, plus pines and bushes from Floating Islands' Art/Trees. Build those scenes first. Rebuilding overwrites the catalog; ids must never change, saved
// scenes refer to pieces by id.
public static class SceneEditorSceneBuilder
{
    const string Root = "Assets/SceneEditor";
    const string ScenePath = "Assets/Scenes/SceneEditor.unity";
    const string CatalogPath = Root + "/Catalog/PieceCatalog.asset";
    const string PiecesFolder = Root + "/Catalog/Pieces";
    const string Islands = "Assets/FloatingIslands";
    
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

    // Category order in the editor's panel; a piece's category is the start of its id ("islands/large").
    static readonly string[] Categories = { "islands", "trees", "plants", "rocks", "sky", "city", "sea", "home" };

    // Share of the frame's height a new piece fills when it is added (sets its starting distance).
    const float StartFrameShare = 0.25f;

    static PieceCatalog BuildCatalog()
    {
        EnsureFolder(PiecesFolder);
        using var sources = new SourceScenes();
        var saved = new System.Collections.Generic.HashSet<string>();

        // A copy of a scene object, saved as a prefab: at the origin, unturned, without the scripts that
        // move it about (the editor places every piece; in-place motion such as swaying stays).
        PieceCatalog.Piece FromScene(string id, string name, string scene, string path, string fbx = null,
            float? distance = null, float? scale = null)
        {
            var source = sources.Find(scene, path, fbx);
            var copy = Object.Instantiate(source.gameObject);
            copy.name = name;
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            foreach (var mover in copy.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && Movers.Contains(m.GetType().Name)))
                Object.DestroyImmediate(mover);
            // Named after the id, so a rebuild overwrites the same file and keeps its GUID.
            string file = $"{PiecesFolder}/{id.Replace('/', '-')}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(copy, file);
            saved.Add(file);
            Object.DestroyImmediate(copy);

            // Same size as in its scene; it starts where it fills a quarter of the frame.
            float size = source.lossyScale.x;
            var renderers = source.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer or SkinnedMeshRenderer).ToArray();
            float height = renderers.Length == 0 ? 1f : renderers.Select(r => r.bounds.size.y).Max();
            float start = Mathf.Clamp(height / (StartFrameShare * 2f * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad)), 4f, 700f);
            return Piece(id, name, prefab, distance ?? Mathf.Round(start), scale ?? Mathf.Round(size * 100f) / 100f);
        }

        GameObject Tree(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Islands}/Art/Trees/{name}.fbx");

        var catalog = AssetDatabase.LoadAssetAtPath<PieceCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<PieceCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        catalog.categories = Categories;
        // Ids are forever: add new pieces, never rename or remove one.
        catalog.pieces = new[]
        {
            FromScene("islands/large", "Island Large", "FloatingIslands", "Islands/Island_Big", distance: 70f, scale: 1f),
            FromScene("islands/medium", "Island Medium", "FloatingIslands", "Islands/Island_Right", distance: 90f, scale: 1f),
            FromScene("islands/small", "Island Small", "FloatingIslands", "Islands/Island_Top", distance: 120f, scale: 1f),

            Piece("trees/pine-1", "Pine 1", Tree("Pine_1"), 40f, 6.8f),
            Piece("trees/pine-2", "Pine 2", Tree("Pine_2"), 40f, 6.8f),
            Piece("trees/pine-3", "Pine 3", Tree("Pine_3"), 40f, 6.8f),
            Piece("trees/bush-round", "Round bush", Tree("Bush_Round"), 30f, 2.5f),
            Piece("trees/bush-flowers", "Flowering bush", Tree("Bush_Flowers"), 30f, 2.5f),
            FromScene("trees/fir-a", "Fir A", "AuroraLake", "Landscape/Forest", "Fir_A"),
            FromScene("trees/fir-b", "Fir B", "AuroraLake", "Landscape/Forest", "Fir_B"),
            FromScene("trees/fir-c", "Fir C", "AuroraLake", "Landscape/Forest", "Fir_C"),
            FromScene("trees/dead", "Dead tree", "FireflyForest", "Forest/Trees_Near", "DeadTree"),

            FromScene("plants/fern", "Fern", "FireflyForest", "Forest/Undergrowth", "Fern"),
            FromScene("plants/mushrooms", "Mushrooms", "FireflyForest", "Forest/Undergrowth", "Mushrooms"),
            FromScene("plants/stump", "Stump", "FireflyForest", "Forest/Undergrowth", "Stump"),
            FromScene("plants/log", "Log", "FireflyForest", "Forest/Undergrowth", "Log"),

            FromScene("rocks/mossy", "Mossy rocks", "AuroraLake", "Landscape/ShoreRocks"),
            FromScene("rocks/boulder", "Boulder", "Underwater", "Seabed/Rocks_Left", "boulder_01"),
            FromScene("rocks/rock", "Rock", "Underwater", "Seabed/Rocks_Left", "rock_07"),

            FromScene("sky/cloud-long", "Long cloud", "FloatingIslands", "Clouds/Cloud_FarHigh", distance: 360f, scale: 1f),
            FromScene("sky/cloud-puffy", "Puffy cloud", "FloatingIslands", "Clouds/Cloud_FarRight", distance: 300f, scale: 1f),
            FromScene("sky/sun", "Sun", "FloatingIslands", "Sky/Sun", distance: 650f, scale: 1f),
            FromScene("sky/moon", "Moon", "FireflyForest", "Sky/Moon"),

            FromScene("city/tower-pointed", "Pointed tower", "NeonCity", "City/Buildings_Near", "Tower_Pointed"),
            FromScene("city/tower-spire", "Spire tower", "NeonCity", "City/Buildings_Near", "Tower_Spire"),
            FromScene("city/tower-round", "Round tower", "NeonCity", "City/Buildings_Near", "Tower_Round"),
            FromScene("city/tower-block", "Block tower", "NeonCity", "City/Buildings_Near", "Tower_Block"),
            FromScene("city/hover-car", "Flying car", "NeonCity", "Traffic/FlyingCar_01"),
            FromScene("city/neon-24h", "Neon sign", "NeonCity", "City/NeonSign_24H"),

            FromScene("sea/tube-coral", "Tube coral", "Underwater", "Seabed/Reef_Left", "TubeCoral"),
            FromScene("sea/branch-coral", "Branch coral", "Underwater", "Seabed/Reef_Left", "BranchCoral"),
            FromScene("sea/anemone", "Anemone", "Underwater", "Seabed/Reef_Left", "Anemone"),
            FromScene("sea/seaweed", "Seaweed", "Underwater", "Seabed/Reef_Left", "SeaweedClump"),
            FromScene("sea/starfish", "Starfish", "Underwater", "Seabed/Reef_Left", "Starfish"),
            FromScene("sea/kelp", "Kelp", "Underwater", "Kelp/Kelp_L1"),
            FromScene("sea/jellyfish", "Jellyfish", "Underwater", "Life/Jellyfish"),

            FromScene("home/plant", "Potted plant", "CozyRoom", "Plant"),
            FromScene("home/books", "Books", "CozyRoom", "Shelf/Books"),
            FromScene("home/teacup", "Teacup", "CozyRoom", "Shelf/Mug"),
            FromScene("home/lamp", "Floor lamp", "CozyRoom", "FloorLamp"),
        };
        foreach (var piece in catalog.pieces)
        {
            if (piece.prefab == null) throw new System.Exception($"Piece '{piece.id}' has no prefab.");
            if (!Categories.Contains(PieceCatalog.Category(piece))) throw new System.Exception($"Piece '{piece.id}' has no category.");
        }
        // Prefabs of pieces no longer built (renamed files) would only be clutter.
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PiecesFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!saved.Contains(path)) AssetDatabase.DeleteAsset(path);
        }
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        return catalog;
    }

    // Scripts that move a piece across the scene (drifts, flights). Swaying in place is kept.
    static readonly string[] Movers = { "IslandsCloudDrift", "CityFlyingCar", "JellyfishDrift" };

    // The scenes the pieces come from, each opened once (additively) and closed at the end.
    sealed class SourceScenes : System.IDisposable
    {
        readonly System.Collections.Generic.Dictionary<string, UnityEngine.SceneManagement.Scene> _open = new();

        // "Root/Child" in that scene; with an fbx name, the first instance of that model inside it.
        public Transform Find(string scene, string path, string fbx)
        {
            if (!_open.TryGetValue(scene, out var opened))
                _open[scene] = opened = EditorSceneManager.OpenScene($"Assets/Scenes/{scene}.unity", OpenSceneMode.Additive);
            var split = path.Split('/', 2);
            var group = opened.GetRootGameObjects().Where(r => r.name == split[0])
                .Select(r => split.Length > 1 ? r.transform.Find(split[1]) : r.transform).FirstOrDefault(t => t != null)
                ?? throw new System.Exception($"'{path}' not found in {scene}: build that scene first.");
            if (fbx == null) return group;
            return group.GetComponentsInChildren<Transform>()
                       .FirstOrDefault(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject) &&
                                            System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(
                                                PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject))) == fbx)
                   ?? throw new System.Exception($"No '{fbx}' model under '{path}' in {scene}.");
        }

        public void Dispose()
        {
            foreach (var scene in _open.Values) EditorSceneManager.CloseScene(scene, true);
        }
    }

    static PieceCatalog.Piece Piece(string id, string name, GameObject prefab, float distance, float scale = 1f) =>
        new() { id = id, name = name, prefab = prefab, distance = distance, scale = scale };
}
