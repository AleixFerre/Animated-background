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
    static readonly string[] Categories = { "islands", "trees", "plants", "rocks", "sky", "city", "sea", "home", "furniture", "lights", "build", "animals" };

    // Share of the frame's height a new piece fills when it is added (sets its starting distance).
    const float StartFrameShare = 0.25f;

    static PieceCatalog BuildCatalog()
    {
        EnsureFolder(PiecesFolder);
        using var sources = new SourceScenes();
        var saved = new System.Collections.Generic.HashSet<string>();

        // A copy of a scene object, saved as a prefab: at the origin, unturned, without the scripts that
        // move it about (the editor places every piece; in-place motion such as swaying stays). With centered, its
        // pivot is the middle of its base (for objects whose own origin is elsewhere, like the books' left end).
        PieceCatalog.Piece FromScene(string id, string name, string scene, string path, string fbx = null,
            float? distance = null, float? scale = null, bool centered = false)
        {
            var source = sources.Find(scene, path, fbx);
            var copy = Object.Instantiate(source.gameObject);
            copy.name = name;
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            foreach (var mover in copy.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null && Movers.Contains(m.GetType().Name)))
                Object.DestroyImmediate(mover);
            if (centered)
            {
                var parts = copy.GetComponentsInChildren<Renderer>();
                var box = parts[0].bounds;
                foreach (var r in parts) box.Encapsulate(r.bounds);
                var root = new GameObject(name);
                copy.transform.SetParent(root.transform, false);
                copy.transform.localPosition = new Vector3(-box.center.x, -box.min.y, -box.center.z);
                copy = root;
            }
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

        // A model from Art/ (downloaded, see Art/CREDITS.md; made by Tools/CatalogImport) scaled to its real
        // size: "h" = metres tall, "w" = metres along its longest side (rugs, floors, clouds, fish).
        PieceCatalog.Piece FromArt(string id, string name, string file, string measure, float metres)
        {
            var model = ArtModel(file);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            var renderers = instance.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            Object.DestroyImmediate(instance);
            float longest = Mathf.Max(bounds.size.x, bounds.size.z);
            float scale = metres / Mathf.Max(measure == "w" ? longest : bounds.size.y, 1e-4f);
            // Flat pieces (rugs, floors) start as if they were as tall as half their length.
            float shown = Mathf.Max(bounds.size.y, longest * 0.5f) * scale;
            float start = Mathf.Clamp(shown / (StartFrameShare * 2f * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad)), 2f, 900f);
            return Piece(id, name, model, Mathf.Round(start * 10f) / 10f, Mathf.Round(scale * 10000f) / 10000f);
        }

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
            // The Cozy Room shelf's books, one piece per run: the long lower row (the old two-row "Books" piece kept
            // its id), the short upper row and the stack of three.
            FromScene("home/books", "Long row of books", "CozyRoom", "Shelf/Books/Lower", centered: true),
            FromScene("home/books-short", "Short row of books", "CozyRoom", "Shelf/Books/Upper", centered: true),
            FromScene("home/books-stack", "Stack of books", "CozyRoom", "Shelf/Books/Stack", centered: true),
            FromScene("home/teacup", "Teacup", "CozyRoom", "Shelf/Mug"),
            FromScene("home/lamp", "Floor lamp", "CozyRoom", "FloorLamp"),

            // BEGIN Tools/CatalogImport (generated by emit.py: edit Tools/CatalogImport/pieces.py instead)
            FromArt("furniture/bed-double", "Double bed", "Furniture/BedDouble", "h", 1.1f),
            FromArt("furniture/bed-single", "Single bed", "Furniture/BedSingle", "h", 1.0f),
            FromArt("furniture/bookcase", "Bookcase", "Furniture/Bookcase", "h", 2.0f),
            FromArt("furniture/wardrobe", "Wardrobe", "Furniture/Wardrobe", "h", 2.0f),
            FromArt("furniture/tv-stand", "TV stand", "Furniture/TvStand", "h", 0.55f),
            FromArt("furniture/dresser", "Dresser", "Furniture/Dresser", "h", 0.85f),
            FromArt("furniture/shelf-large", "Large shelf", "Furniture/ShelfLarge", "h", 1.9f),
            FromArt("furniture/chair-wood", "Wooden chair", "Furniture/ChairWood", "h", 0.95f),
            FromArt("furniture/chair-bentwood", "Bentwood chair", "Furniture/ChairBentwood", "h", 0.9f),
            FromArt("furniture/armchair", "Armchair", "Furniture/Armchair", "h", 0.9f),
            FromArt("furniture/office-chair", "Office chair", "Furniture/OfficeChair", "h", 1.15f),
            FromArt("furniture/nightstand", "Nightstand", "Furniture/Nightstand", "h", 0.55f),
            FromArt("furniture/shelf-small", "Small shelf", "Furniture/ShelfSmall", "h", 0.45f),
            FromArt("furniture/couch-large", "Large couch", "Furniture/CouchLarge", "h", 0.85f),
            FromArt("furniture/couch-medium", "Couch", "Furniture/CouchMedium", "h", 0.85f),
            FromArt("furniture/couch-small", "Loveseat", "Furniture/CouchSmall", "h", 0.85f),
            FromArt("furniture/couch-l", "Corner couch", "Furniture/CouchL", "h", 0.85f),
            FromArt("furniture/desk", "Desk", "Furniture/Desk", "h", 0.76f),
            FromArt("furniture/table", "Table", "Furniture/Table", "h", 0.76f),
            FromArt("furniture/table-round", "Round table", "Furniture/TableRound", "h", 0.75f),
            
            FromArt("lights/candles", "Candles", "Lights/Candles", "h", 0.25f),
            FromArt("lights/campfire", "Campfire", "Lights/Campfire", "h", 1.0f),
            FromArt("lights/torch", "Torch", "Lights/Torch", "h", 1.8f),
            FromArt("lights/pendant-light", "Pendant light", "Lights/PendantLight", "h", 1.2f),
            FromArt("lights/light-cube", "Cube light", "Lights/LightCube", "h", 1.0f),
            FromArt("lights/desk-lamp", "Desk lamp", "Lights/DeskLamp", "h", 0.5f),
            FromArt("lights/floor-light", "Floor light", "Lights/FloorLight", "h", 1.6f),
            FromArt("lights/table-lamp", "Shade lamp", "Lights/TableLamp", "h", 1.5f),
            
            FromArt("home/guitar", "Guitar", "Home/Guitar", "h", 1.0f),
            FromArt("home/cactus-pot", "Potted cactus", "Home/CactusPot", "h", 0.9f),
            FromArt("home/monstera", "Monstera", "Home/Monstera", "h", 0.9f),
            FromArt("home/plant-big", "Big houseplant", "Home/PlantBig", "h", 1.0f),
            FromArt("home/snake-plant", "Snake plant", "Home/SnakePlant", "h", 0.9f),
            FromArt("home/plant-palm", "Potted palm", "Home/PlantPalm", "h", 1.3f),
            FromArt("home/rug-round", "Round rug", "Home/RugRound", "w", 2.0f),
            FromArt("home/rug", "Rug", "Home/Rug", "w", 2.4f),
            FromArt("home/radio", "Radio", "Home/Radio", "h", 0.2f),
            FromArt("home/tv", "TV", "Home/Tv", "h", 0.75f),
            
            FromArt("build/arch", "Stone arch", "Build/Arch", "h", 4.0f),
            FromArt("build/column", "Column", "Build/Column", "h", 3.0f),
            FromArt("build/column-round", "Round column", "Build/ColumnRound", "h", 3.0f),
            FromArt("build/pedestal", "Pedestal", "Build/Pedestal", "h", 1.1f),
            FromArt("build/arch-door", "Arched door", "Build/ArchDoor", "h", 2.4f),
            FromArt("build/door-wood", "Wooden door", "Build/DoorWood", "h", 2.1f),
            FromArt("build/door-white", "White door", "Build/DoorWhite", "h", 2.1f),
            FromArt("build/door-double", "Double door", "Build/DoorDouble", "h", 2.2f),
            FromArt("build/fence-rail", "Rail fence", "Build/FenceRail", "h", 1.1f),
            FromArt("build/fence-picket", "Picket fence", "Build/FencePicket", "h", 1.0f),
            FromArt("build/floor-stone", "Stone floor", "Build/FloorStone", "w", 2.0f),
            FromArt("build/floor-tile", "Tile floor", "Build/FloorTile", "w", 2.0f),
            FromArt("build/floor-wood", "Wood floor", "Build/FloorWood", "w", 2.0f),
            FromArt("build/stairs", "Stairs", "Build/Stairs", "h", 2.0f),
            FromArt("build/hedge", "Hedge wall", "Build/Hedge", "h", 1.8f),
            FromArt("build/wall-stone", "Stone wall", "Build/WallStone", "h", 3.0f),
            FromArt("build/wall-wood", "Wooden wall", "Build/WallWood", "h", 2.0f),
            FromArt("build/window-arched", "Wooden window", "Build/WindowArched", "h", 1.6f),
            FromArt("build/window-large", "Large window", "Build/WindowLarge", "h", 1.6f),
            FromArt("build/window-round", "Arched window", "Build/WindowRound", "h", 1.6f),
            FromArt("build/window", "Window", "Build/Window", "h", 1.4f),
            
            FromArt("trees/autumn", "Autumn tree", "Trees/Autumn", "h", 6.0f),
            FromArt("trees/birch", "Birch", "Trees/Birch", "h", 8.0f),
            FromArt("trees/birch-snow", "Snowy birch", "Trees/BirchSnow", "h", 8.0f),
            FromArt("trees/pine-autumn", "Autumn pine", "Trees/PineAutumn", "h", 7.0f),
            FromArt("trees/pine-snow", "Snowy pine", "Trees/PineSnow", "h", 8.0f),
            FromArt("trees/palm", "Palm tree", "Trees/Palm", "h", 7.0f),
            FromArt("trees/acacia", "Acacia", "Trees/Acacia", "h", 6.0f),
            FromArt("trees/oak", "Oak", "Trees/Oak", "h", 8.0f),
            FromArt("trees/round", "Round tree", "Trees/Round", "h", 5.0f),
            FromArt("trees/red-maple", "Red maple", "Trees/RedMaple", "h", 7.0f),
            FromArt("trees/bushy", "Bushy tree", "Trees/Bushy", "h", 6.0f),
            
            FromArt("plants/bush-snow", "Snowy bush", "Plants/BushSnow", "h", 1.2f),
            FromArt("plants/bush-berries", "Berry bush", "Plants/BushBerries", "h", 1.2f),
            FromArt("plants/cactus", "Cactus", "Plants/Cactus", "h", 2.5f),
            FromArt("plants/cactus-flowers", "Flowering cactus", "Plants/CactusFlowers", "h", 1.8f),
            FromArt("plants/flower", "Flower", "Plants/Flower", "h", 0.4f),
            FromArt("plants/flower-group", "Flowers", "Plants/FlowerGroup", "h", 0.4f),
            FromArt("plants/flowers-blue", "Blue flowers", "Plants/FlowersBlue", "h", 0.5f),
            FromArt("plants/lilypad", "Water lily", "Plants/Lilypad", "w", 1.0f),
            FromArt("plants/grass", "Grass", "Plants/Grass", "h", 0.4f),
            FromArt("plants/tall-grass", "Tall grass", "Plants/TallGrass", "h", 0.8f),
            FromArt("plants/pumpkin", "Pumpkin", "Plants/Pumpkin", "h", 0.4f),
            
            FromArt("rocks/grey-cluster", "Grey rocks", "Rocks/GreyCluster", "h", 1.5f),
            FromArt("rocks/red", "Red rock", "Rocks/Red", "h", 3.0f),
            FromArt("rocks/red-large", "Large red rock", "Rocks/RedLarge", "h", 4.0f),
            FromArt("rocks/mossy-medium", "Mossy boulder", "Rocks/MossyMedium", "h", 2.0f),
            FromArt("rocks/snow", "Snowy rock", "Rocks/Snow", "h", 2.0f),
            
            FromArt("sky/cloud-lowpoly", "Low-poly cloud", "Sky/CloudLowpoly", "w", 40.0f),
            FromArt("sky/cloud-flat", "Flat cloud", "Sky/CloudFlat", "w", 60.0f),
            FromArt("sky/cloud-round", "Round cloud", "Sky/CloudRound", "w", 30.0f),
            FromArt("sky/planet-ringed", "Ringed planet", "Sky/PlanetRinged", "w", 80.0f),
            FromArt("sky/planet-gas", "Gas giant", "Sky/PlanetGas", "w", 60.0f),
            FromArt("sky/planet-earth", "Earth-like planet", "Sky/PlanetEarth", "w", 60.0f),
            
            FromArt("city/bench", "Park bench", "City/Bench", "h", 0.9f),
            FromArt("city/apartment", "Apartment block", "City/Apartment", "h", 15.0f),
            FromArt("city/car", "Car", "City/Car", "h", 1.45f),
            FromArt("city/pickup", "Pickup truck", "City/Pickup", "h", 1.8f),
            FromArt("city/sports-car", "Sports car", "City/SportsCar", "h", 1.2f),
            FromArt("city/big-building", "Big building", "City/BigBuilding", "h", 14.0f),
            FromArt("city/house", "House", "City/House", "h", 7.0f),
            FromArt("city/town-house", "Town house", "City/TownHouse", "h", 10.0f),
            FromArt("city/arrow-sign", "Arrow sign", "City/ArrowSign", "h", 2.2f),
            FromArt("city/street-light", "Street light", "City/StreetLight", "h", 5.0f),
            FromArt("city/traffic-light", "Traffic light", "City/TrafficLight", "h", 5.0f),
            FromArt("city/wheelie-bin", "Wheelie bin", "City/WheelieBin", "h", 1.1f),
            
            FromArt("sea/clownfish", "Clownfish", "Sea/Clownfish", "w", 0.15f),
            FromArt("sea/angelfish", "Angelfish", "Sea/Angelfish", "w", 0.3f),
            FromArt("sea/lionfish", "Lionfish", "Sea/Lionfish", "w", 0.35f),
            FromArt("sea/pufferfish", "Pufferfish", "Sea/Pufferfish", "w", 0.3f),
            FromArt("sea/shark", "Shark", "Sea/Shark", "w", 3.0f),
            
            FromArt("animals/deer", "Deer", "Animals/Deer", "h", 1.6f),
            FromArt("animals/stag", "Stag", "Animals/Stag", "h", 2.0f),
            FromArt("animals/fox", "Fox", "Animals/Fox", "h", 0.45f),
            // END Tools/CatalogImport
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

    // Scripts that move a piece by themselves (drifts, flights, the islands' bob): in the editor a piece only moves with
    // the animations it is given. Swaying in place (plants, kelp) and lights that flicker are kept.
    static readonly string[] Movers = { "IslandsCloudDrift", "CityFlyingCar", "JellyfishDrift", "IslandBob" };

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

    // Art/<file>.fbx with URP materials from its own material descriptions, no animation, cameras or lights.
    // Reimports only if a setting changed.
    static GameObject ArtModel(string file)
    {
        string path = $"{Root}/Art/{file}.fbx";
        var importer = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new System.Exception($"Not a model: {path}");
        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription
            || importer.importAnimation || importer.animationType != ModelImporterAnimationType.None
            || importer.importCameras || importer.importLights || importer.importBlendShapes)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static PieceCatalog.Piece Piece(string id, string name, GameObject prefab, float distance, float scale = 1f) =>
        new() { id = id, name = name, prefab = prefab, distance = distance, scale = scale };
}
