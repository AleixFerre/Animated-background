using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static BackgroundSceneKit;

// Builds Assets/Scenes/FloatingIslands.unity: a sunset sky with three stylised floating islands,
// drifting clouds, a flock of gulls now and then and a faint whale swimming far away.
// The islands (Art/Islands/*.fbx) are sculpted and hand-painted in Blender: faceted rock cliffs,
// grass caps, carved streams and pools, boulders, and empties marking where the waterfalls
// leave the rock and where the pines stand. This builder lights them (Shaders/PaintedTerrain,
// Shaders/StylizedWater), plants the pines and hangs a waterfall ribbon from every lip marker.
// Sky, sun, clouds and mist are procedural. The camera never moves (the person is composited
// over it). Run again to rebuild the scene from scratch.
public static class FloatingIslandsSceneBuilder
{
    const string Root = "Assets/FloatingIslands";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string RealMaterials = Root + "/Materials";
    const string Art = Root + "/Art";
    const string Meshes = Root + "/Meshes";
    const string ScenePath = "Assets/Scenes/FloatingIslands.unity";

    // The camera sits at the origin looking straight down +z, so the layout can be written
    // in screen fractions (see ScreenPoint) and the sky dome's horizon lands mid-frame.
    const float FieldOfView = 40f;

    // Pines are 1 unit tall in their FBX; a tree spot of scale 1 gets a pine this tall.
    const float PineHeight = 6.8f;
    const float BushSize = 1.5f;

    [MenuItem("Tools/Animated Background/Build Floating Islands Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- procedural textures (sky, sun, clouds, mist, waterfall) ----------
        // The frame spans elevations -20..20 degrees, i.e. v 0.39..0.61 on the dome: the
        // design's three colours are packed into that band, horizon peach at the bottom.
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#f8c9a6"), (0.40f, "#f8c9a6"), (0.49f, "#d9c6d8"), (0.60f, "#7db4ec"), (1.00f, "#5f9ade")), mipmaps: false);
        var sunTexture = SaveTexture(Textures + "/PH_SunDisk.png", Procedural(128, 128, SunPixel));
        var dotTexture = SaveTexture(Textures + "/PH_SoftDot.png", SoftDot(64, 0.3f));
        var cloudWideTexture = SaveTexture(Textures + "/PH_CloudWide.png", Procedural(256, 128, (u, v) => CloudPixel(u * 2f, v, 0.2f, WideCloud)));
        var cloudPuffyTexture = SaveTexture(Textures + "/PH_CloudPuffy.png", Procedural(128, 128, (u, v) => CloudPixel(u, v, 0.24f, PuffyCloud)));
        var streakTexture = SaveTexture(Textures + "/PH_WaterfallStreaks.png", Procedural(64, 256, StreakPixel), wrap: TextureWrapMode.Repeat);
        var cellTexture = SaveTexture(Textures + "/PH_WaterfallCells.png", Procedural(128, 128, CellPixel), wrap: TextureWrapMode.Repeat);

        // ---------- materials ----------
        // The islands' colour is painted into their vertex colours in Blender; the materials
        // only set how each surface takes the light.
        var mats = new SceneMaterials
        {
            Rock = TerrainMaterial(RealMaterials + "/M_IslandRock.mat", Color.white, Hex("#5e4f80"), 1.1f, 0.22f, 0.05f, 0.18f, 0.22f),
            Grass = TerrainMaterial(RealMaterials + "/M_IslandGrass.mat", Hex("#e6ebe0"), Hex("#55708a"), 1.0f, 0.28f, -0.05f, 0.3f, 0.12f, 0.86f),
            Stone = TerrainMaterial(RealMaterials + "/M_IslandStone.mat", Color.white, Hex("#6a6a96"), 1.0f, 0.35f, 0.05f, 0.25f, 0.2f),
            Water = WaterMaterial(RealMaterials + "/M_IslandWater.mat"),
            Wood = BarkMaterial(RealMaterials + "/M_TreeWood.mat", Hex("#e0cfc6")),
            Pine = LeafMaterial(RealMaterials + "/M_PineLeaves.mat", Art + "/Trees/Textures/LeavesPine.png", Hex("#d8f0c0")),
            LeavesDark = LeafMaterial(RealMaterials + "/M_TreeLeavesDark.mat", Art + "/Trees/Textures/LeavesDark.png", Color.white),
            LeavesLight = LeafMaterial(RealMaterials + "/M_TreeLeavesLight.mat", Art + "/Trees/Textures/LeavesLight.png", Color.white),
            Flowers = LeafMaterial(RealMaterials + "/M_Flowers.mat", Art + "/Trees/Textures/Flowers.png", Color.white),
        };
        // 0x59 = 35 % opacity: a hazy shape far away. IslandsWhaleGlide fades it in and out.
        var whaleMaterial = TransparentLitMaterial(RealMaterials + "/M_Whale.mat", Hex("#5a74a059"));
        var birdMaterial = LitMaterial(RealMaterials + "/M_Gull.mat", Hex("#f1edf3"), 0.1f);
        var skyMaterial = UnlitMaterial(Materials + "/PH_SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var sunMaterial = AdditiveMaterial(Materials + "/PH_Sun.mat", sunTexture, Hex("#fff6dc", 1.6f));
        var haloMaterial = AdditiveMaterial(Materials + "/PH_SunHalo.mat", dotTexture, Hex("#ffd9b0", 0.45f));
        var cloudFarMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudFar.mat", Hex("#fff6f4e6"), cloudWideTexture);
        var cloudFarPuffyMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudFarPuffy.mat", Hex("#fff6f4e6"), cloudPuffyTexture);
        var cloudNearMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudNear.mat", Hex("#fffffff5"), cloudWideTexture);
        var falls = new FallMaterials
        {
            Fall = WaterfallMaterial(Root + "/Materials/M_Waterfall.mat", streakTexture, cellTexture),
            Mist = AdditiveMaterial(Materials + "/PH_Mist.mat", dotTexture, Hex("#ffffff", 0.2f)),
            Splash = TransparentUnlitMaterial(Materials + "/PH_Splash.mat", Hex("#ffffffee"), dotTexture),
        };

        // ---------- models ----------
        var islandRemap = new[] { ("Rock", mats.Rock), ("Grass", mats.Grass), ("Stone", mats.Stone), ("Water", mats.Water) };
        var models = new SceneModels
        {
            Pines = new[] { Tree("Pine_1", mats), Tree("Pine_2", mats), Tree("Pine_3", mats) },
            Bushes = new[] { Tree("Bush_Round", mats), Tree("Bush_Flowers", mats) },
        };
        var whaleModel = RiggedModel(Art + "/Animals/Whale.fbx", ("Whale", whaleMaterial));
        var gullModel = Model(Art + "/Animals/Seagull.fbx", ("Bird", birdMaterial));

        // DefaultPost also turns off the pipeline's tonemapping (it greys out the pastel sky).
        var profile = VolumeProfileAsset(Root + "/Settings/FloatingIslandsVolume.asset", p => DefaultPost(p, 1f, 0.6f, 0.12f));

        // ---------- rendering & light ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        // No CameraDrift: the person is composited over the frame, so the view stays put.
        SpoutCamera(rendering, Vector3.zero, Vector3.zero, FieldOfView, Hex("#f8c9a6"));
        GlobalVolume(rendering, profile);
        // Warm low sun from the right and slightly behind the camera, so the islands show
        // a lit right side and a shaded left/under side.
        var sun = DirectionalLight(rendering, "Sunlight", Hex("#ffe4c8"), 0.95f, new Vector3(38f, -50f, 0f), shadows: true);
        sun.shadowStrength = 1f;
        // Islands at 70-125 m: shadow distance, cascade and bias tuned while this scene runs
        // (restored when it unloads).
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
        Slot("SkyDome", sky, out var domePlaceholder);
        Primitive(PrimitiveType.Sphere, "Dome", domePlaceholder, skyMaterial, Vector3.zero, Vector3.zero, Vector3.one * 2000f);

        // Kept well inside the 1000 m dome (its corner direction makes it ~730 m away).
        Slot("Sun", sky, out var sunPlaceholder, ScreenPoint(0.86f, 0.72f, 650f));
        Primitive(PrimitiveType.Quad, "Halo", sunPlaceholder, haloMaterial, Vector3.zero, Vector3.zero, Vector3.one * 550f);
        Primitive(PrimitiveType.Quad, "Disk", sunPlaceholder, sunMaterial, new Vector3(0f, 0f, -5f), Vector3.zero, Vector3.one * 94f);

        BuildWhale(sky, whaleModel);
        BuildBirds(sky, gullModel);

        // ---------- clouds ----------
        var clouds = Group("Clouds");
        // (sx, sy, depth, width as a fraction of the frame, aspect, speed m/s, sway m)
        Cloud(clouds, "Cloud_FarHigh", cloudFarMaterial, 0.30f, 0.30f, 360f, 0.24f, 2f, 2.4f, 0f);
        Cloud(clouds, "Cloud_FarRight", cloudFarPuffyMaterial, 0.68f, 0.12f, 300f, 0.12f, 1f, 2.0f, 0f);
        Cloud(clouds, "Cloud_FarLow", cloudFarMaterial, 0.36f, 0.74f, 420f, 0.20f, 2f, 1.6f, 0f);
        Cloud(clouds, "Cloud_FarSun", cloudFarMaterial, 0.97f, 0.56f, 400f, 0.22f, 2f, 1.8f, 0f);
        // Big foreground clouds in the bottom corners only sway, so the corners stay framed.
        Cloud(clouds, "Cloud_NearLeft", cloudNearMaterial, 0.10f, 0.93f, 30f, 0.46f, 2f, 0f, 0.8f);
        Cloud(clouds, "Cloud_NearRight", cloudNearMaterial, 0.92f, 0.95f, 32f, 0.40f, 2f, 0f, 0.7f);

        // ---------- islands ----------
        // Each island model is in metres with its grass level at the origin and its front
        // (where its big waterfall pours off) towards the camera. `tilt` tips the top towards
        // the camera, as if seen from a little above; `yaw` turns it about its own up.
        var islands = Group("Islands");
        var big = Island(islands, "Island_Big", islandRemap, models, ScreenPoint(0.22f, 0.45f, 70f), 1f, 22f, -16f,
            amplitude: 0.6f, period: 11f, phase: 0f);
        BuildFalls(big, falls, 13f, 1f);
        var right = Island(islands, "Island_Right", islandRemap, models, ScreenPoint(0.84f, 0.38f, 90f), 1f, 22f, 14f,
            amplitude: 0.7f, period: 13f, phase: 2.1f);
        // Thinner mist here: it sits over the sun's glow, where additive puffs burn out to white.
        BuildFalls(right, falls, 11f, 0.4f);
        Island(islands, "Island_Top", islandRemap, models, ScreenPoint(0.50f, 0.15f, 120f), 1f, 26f, 30f,
            amplitude: 0.8f, period: 9f, phase: 4.2f);
        Debris(big, islandRemap, new[] { new Vector4(12.5f, -6f, -2f, 0.9f), new Vector4(-15f, -8.5f, 3f, 0.7f), new Vector4(8f, -13f, -5f, 0.6f) }, 0.4f);
        Debris(right, islandRemap, new[] { new Vector4(-12.5f, -7f, -1f, 0.8f), new Vector4(14f, -9f, 3f, 0.6f) }, 2.3f);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- layout ----------

    static float HalfHeight(float distance) => Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * distance;
    static float HalfWidth(float distance) => HalfHeight(distance) * 16f / 9f;

    // World point at `distance` that appears at screen fraction (sx from the left, sy from the top).
    static Vector3 ScreenPoint(float sx, float sy, float distance) =>
        new((sx * 2f - 1f) * HalfWidth(distance), (1f - sy * 2f) * HalfHeight(distance), distance);

    // ---------- materials ----------

    class SceneMaterials
    {
        public Material Rock, Grass, Stone, Water, Wood, Pine, LeavesDark, LeavesLight, Flowers;
    }

    class SceneModels
    {
        public GameObject[] Pines, Bushes;
    }

    class FallMaterials
    {
        public Material Fall, Mist, Splash;
    }

    // FloatingIslands/PaintedTerrain: lights the colours painted into the mesh (see the shader).
    static Material TerrainMaterial(string path, Color tint, Color shade, float sun, float ambient, float rampCentre,
        float rampSoftness, float rim, float saturation = 1.05f)
    {
        var material = ShaderMaterial(path, "FloatingIslands/PaintedTerrain");
        material.SetColor("_Tint", tint);
        material.SetColor("_ShadowColor", shade);
        material.SetFloat("_DirectStrength", sun);
        material.SetFloat("_AmbientStrength", ambient);
        material.SetFloat("_RampCenter", rampCentre);
        material.SetFloat("_RampSoftness", rampSoftness);
        material.SetFloat("_RimStrength", rim);
        material.SetColor("_RimColor", Hex("#ffd9a8"));
        material.SetFloat("_RimPower", 3.5f);
        material.SetFloat("_AOStrength", 0.8f);
        material.SetFloat("_BrushScale", 1.2f);
        material.SetFloat("_BrushStrength", 0.06f);
        material.SetFloat("_Saturation", saturation);
        return material;
    }

    static Material WaterMaterial(string path)
    {
        var material = ShaderMaterial(path, "FloatingIslands/StylizedWater");
        material.SetColor("_DeepColor", Hex("#3fa9c4"));
        material.SetColor("_ShallowColor", Hex("#8ad9e4"));
        material.SetColor("_StreakColor", Hex("#c4eef3"));
        material.SetColor("_FoamColor", Hex("#f4fbff"));
        material.SetFloat("_FlowSpeed", 0.9f);
        material.SetFloat("_StreakScale", 1.1f);
        material.SetFloat("_StreakAmount", 0.55f);
        material.SetFloat("_FoamCut", 0.55f);
        material.SetFloat("_FoamNoise", 0.45f);
        material.SetFloat("_LightTint", 0.3f);
        return material;
    }

    static Material WaterfallMaterial(string path, Texture streaks, Texture cells)
    {
        var material = ShaderMaterial(path, "FloatingIslands/Waterfall");
        material.SetTexture("_BaseMap", streaks);
        material.SetTexture("_CellMap", cells);
        material.SetColor("_BodyColor", Hex("#84cbe0"));
        material.SetColor("_SideColor", Hex("#5eafca"));
        material.SetColor("_CoreColor", Hex("#d6f1f7"));
        material.SetColor("_FoamColor", Hex("#eef9ff"));
        material.SetFloat("_ScrollSpeed", 0.35f);
        material.SetFloat("_Repeat", 2.4f);
        material.SetFloat("_Opacity", 0.92f);
        return material;
    }

    // ---------- models ----------

    // Imports an FBX from Art/ with its axis conversion baked in (so nodes come in with no
    // stray -90 degree rotations) and its materials remapped, by name, to the scene's URP
    // materials: nothing is extracted and nothing falls back to the Standard shader.
    static GameObject Model(string path, params (string name, Material material)[] remap)
    {
        if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
            throw new System.Exception($"Model '{path}' not found: the art lives in {Art}.");
        importer.bakeAxisConversion = true;
        importer.useFileScale = true;
        importer.globalScale = 1f;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var (name, material) in remap)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // Same, keeping the skeleton (a rig is needed for a SkinnedMeshRenderer) but no clips:
    // the bones are posed by script.
    static GameObject RiggedModel(string path, params (string name, Material material)[] remap)
    {
        Model(path, remap);
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.animationType = ModelImporterAnimationType.Legacy;
        importer.importAnimation = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // A pine or bush from Art/Trees (Quaternius' Stylized Nature MegaKit), its materials
    // remapped to the scene's bark, leaf and flower materials.
    static GameObject Tree(string name, SceneMaterials mats) =>
        Model($"{Art}/Trees/{name}.fbx", ("Bark", mats.Wood), ("LeavesPine", mats.Pine), ("LeavesLight", mats.LeavesLight),
            ("LeavesDark", mats.LeavesDark), ("Flowers", mats.Flowers));

    static Texture2D ArtTexture(string path, bool normalMap = false)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new System.Exception($"Texture '{path}' not found.");
        importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.alphaIsTransparency = !normalMap;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 1024;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material BarkMaterial(string path, Color tint)
    {
        var material = LitMaterial(path, tint, 0.05f, texture: ArtTexture(Art + "/Trees/Textures/Bark.png"));
        material.SetTexture("_BumpMap", ArtTexture(Art + "/Trees/Textures/Bark_Normal.png", normalMap: true));
        material.SetFloat("_BumpScale", 0.6f);
        material.EnableKeyword("_NORMALMAP");
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Leaf and petal cards: alpha-clipped and two-sided.
    static Material LeafMaterial(string path, string texture, Color tint)
    {
        var material = LitMaterial(path, tint, 0.1f, texture: ArtTexture(texture));
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.45f);
        material.SetFloat("_Cull", (float)CullMode.Off);
        material.SetFloat("_ReceiveShadows", 0f);
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // The imported model as a prefab instance named "Model" (or `name`) inside a slot.
    static Transform Instance(GameObject model, Transform parent, string name, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        go.name = name;
        var t = go.transform;
        t.localPosition = position;
        t.localRotation = rotation;
        t.localScale = scale;
        // Islands and trees cast and receive the sun's shadows (relief); water only shows them.
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var water = r.name.StartsWith("Water");
            r.shadowCastingMode = water ? ShadowCastingMode.Off : ShadowCastingMode.On;
            r.receiveShadows = !water;
        }
        return t;
    }

    static void NoShadows(GameObject go)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    // URP Lit, alpha blended, still writing depth so a see-through body doesn't show its
    // own fins through itself.
    static Material TransparentLitMaterial(string path, Color color)
    {
        var material = LitMaterial(path, color, 0.1f);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_ZWriteControl", 1f);
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- islands ----------

    // The slot carries IslandBob; its "Model" is Art/Islands/<name>.fbx, tipped towards the
    // camera by `tilt` and turned by `yaw`. Pines and bushes stand on the model's TreeSpot_i /
    // BushSpot_i empties (placed on the grass in Blender, clear of the water), each with its
    // own turn, so they ride along with the tilt and the bob. Returns the model.
    static Transform Island(Transform parent, string name, (string, Material)[] remap, SceneModels models,
        Vector3 position, float scale, float tilt, float yaw, float amplitude, float period, float phase)
    {
        var slot = Group(name, parent, position);
        var asset = Model($"{Art}/Islands/{name}.fbx", remap);
        var model = Instance(asset, slot, "Model", Vector3.zero,
            Quaternion.AngleAxis(-tilt, Vector3.right) * Quaternion.AngleAxis(yaw, Vector3.up), Vector3.one * scale);

        var spots = model.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("TreeSpot_") || t.name.StartsWith("BushSpot_")).ToList();
        var trees = Group("Trees", model);
        var t0 = 0; var b0 = 0;
        foreach (var spot in spots)
        {
            var tree = spot.name.StartsWith("Tree");
            var index = tree ? t0++ : b0++;
            var prefab = tree ? models.Pines[index % models.Pines.Length] : models.Bushes[index % models.Bushes.Length];
            var size = spot.localScale.x * (tree ? PineHeight : BushSize);
            var yawTree = (index * 137.5f + spot.localPosition.x * 40f) % 360f;
            // Sunk a little so the trunk or the bush sits in the grass, not on its surface.
            Instance(prefab, trees, $"{(tree ? "Pine" : "Bush")}_{index}", spot.localPosition - Vector3.up * (tree ? 0.15f : 0.25f) * spot.localScale.x,
                Quaternion.Euler(0f, yawTree, 0f), Vector3.one * size);
        }

        var bob = slot.gameObject.AddComponent<IslandBob>();
        Set(bob, "amplitude", amplitude);
        Set(bob, "period", period);
        Set(bob, "phase", phase);
        return model;
    }

    // Loose rocks hanging around an island, each bobbing on its own: pieces Debris_0..2 of
    // Art/Islands/IslandDebris.fbx (same painted rock). (x, y, z, scale) in the island model's
    // space, so they follow its float.
    static void Debris(Transform model, (string, Material)[] remap, Vector4[] rocks, float phase)
    {
        var asset = Model($"{Art}/Islands/IslandDebris.fbx", remap);
        var group = Group("Debris", model.parent);
        for (var i = 0; i < rocks.Length; i++)
        {
            var r = rocks[i];
            var source = asset.transform.Find($"Debris_{i % 3}") ?? throw new System.Exception($"IslandDebris.fbx has no Debris_{i % 3}.");
            var holder = Group($"Rock_{i}", group, model.localRotation * (new Vector3(r.x, r.y, r.z) * model.localScale.x));
            var rock = Object.Instantiate(source.gameObject, holder);
            rock.name = "Model";
            rock.transform.localPosition = Vector3.zero;
            rock.transform.localRotation = Quaternion.Euler(i * 23f, i * 83f + 20f, i * 17f);
            rock.transform.localScale = Vector3.one * r.w;
            NoShadows(rock);
            var bob = holder.gameObject.AddComponent<IslandBob>();
            Set(bob, "amplitude", 0.35f + 0.1f * i);
            Set(bob, "period", 7f + 2.3f * i);
            Set(bob, "phase", phase + i * 1.9f);
            Set(bob, "rockDegrees", 4f);
        }
    }

    // ---------- waterfalls ----------

    // One fall for every Lip_<name>_L/R/F trio in the model: L and R are the two sides of the
    // stream where it leaves the rock (at the water surface), F a point one metre downstream.
    // "Big" falls `bigLength` metres into the void and ends in drips; any other lip drops onto
    // the <name>_Base marker below it (the pool), where it splashes.
    static void BuildFalls(Transform model, FallMaterials mats, float bigLength, float mist)
    {
        var markers = model.GetComponentsInChildren<Transform>().ToDictionary(t => t.name, t => t);
        foreach (var left in markers.Keys.Where(k => k.StartsWith("Lip_") && k.EndsWith("_L")).ToList())
        {
            var name = left.Substring(4, left.Length - 6);
            var l = markers[left].localPosition;
            var r = markers[$"Lip_{name}_R"].localPosition;
            var f = markers[$"Lip_{name}_F"].localPosition;
            var centre = (l + r) * 0.5f;
            var lip = new Lip
            {
                Centre = centre,
                Width = Vector3.Distance(l, r),
                Across = (r - l).normalized,
                Normal = Vector3.up,
                Flow = Vector3.ProjectOnPlane(f - centre, Vector3.up).normalized,
            };
            var isBig = name == "Big";
            var hasBase = markers.TryGetValue($"{name}_Base", out var basePoint);
            var length = isBig || !hasBase ? bigLength : centre.y - basePoint.localPosition.y + 0.5f;
            BuildWaterfall(model, $"Waterfall_{name}", lip, length, isBig, mats, mist);
            if (!isBig && hasBase)
            {
                var splash = new GameObject($"Splash_{name}");
                splash.transform.SetParent(model, false);
                splash.transform.localPosition = basePoint.localPosition + Vector3.up * 0.1f;
                splash.transform.localRotation = Quaternion.LookRotation(Vector3.up, lip.Flow);
                SetupSplash(splash, mats.Splash, lip.Width, 0.6f);
            }
        }
    }

    struct Lip
    {
        public Vector3 Centre;   // where the stream leaves the rock, model space
        public float Width;      // width of the stream there, metres
        public Vector3 Across;   // unit, along the lip from the left edge to the right one
        public Vector3 Normal;   // the water surface's up
        public Vector3 Flow;     // unit, along the water surface towards the lip
    }

    // One continuous ribbon of falling water in the island model's space: it starts `Back`
    // metres up the stream, lying just on the water and fading in there, runs to the lip,
    // bends over it and drops straight down the island (it tilts with it, as if the camera
    // looked down on a level island). It keeps the stream's width all the way down (just 4 %
    // narrower at the bottom: a fall that fans out reads as a horse's tail). A big fall turns
    // square to the camera over its first metres and its end breaks into holes and drips
    // (shader); a small one plunges into its pool. The mesh is saved under Meshes/.
    const float Back = 1.0f;          // metres of ribbon on the stream before the lip
    const float Lift = 0.06f;         // above the water, so it never z-fights with it
    const float BendRadius = 0.5f;    // radius of the curve over the lip, metres
    const float StreamDensity = 2.2f; // streaks per metre on the stream vs. in the fall

    static void BuildWaterfall(Transform model, string name, Lip lip, float length, bool big, FallMaterials mats, float mist)
    {
        var slot = Slot(name, model, out var placeholder, lip.Centre);
        var lipWorld = model.TransformPoint(lip.Centre);
        var toCamera = model.InverseTransformDirection(-lipWorld);
        var mesh = WaterfallMesh(lip, length, toCamera, big, out var bottom);
        mesh.name = $"{name}_{model.parent.name}";
        EnsureFolder(Meshes);
        var path = $"{Meshes}/{mesh.name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);

        var fall = new GameObject("Fall");
        fall.transform.SetParent(placeholder, false);
        fall.AddComponent<MeshFilter>().sharedMesh = mesh;
        fall.AddComponent<MeshRenderer>().sharedMaterial = mats.Fall;
        NoShadows(fall);

        if (big && mist > 0f)
        {
            // A faint veil where the drips break up; the end itself is drawn by the shader.
            var mistObject = new GameObject("Mist");
            mistObject.transform.SetParent(slot, false);
            mistObject.transform.localPosition = bottom + Vector3.up * (length * 0.15f);
            SetupMist(mistObject, mats.Mist, mist * 0.25f);
        }
    }

    // Vertices are relative to the lip centre. Rows run from the start on the stream (uv.y = 1)
    // to the bottom (uv.y = 0); u goes across, 0 on the left edge. uv2.x = foam, uv2.y = how far into its thinning end.
    static Mesh WaterfallMesh(Lip lip, float length, Vector3 toCamera, bool big, out Vector3 bottom)
    {
        var rows = new List<(Vector3 centre, Vector3 across, float width, float texture, float alpha, float foam, float erode)>();
        var width = lip.Width * 1.04f;
        var lift = lip.Normal * Lift;

        // On the stream: flat, fading in, turning to foam just before the lip.
        const int surfaceRows = 6;
        for (var i = 0; i <= surfaceRows; i++)
        {
            var k = i / (float)surfaceRows;
            var alpha = Mathf.SmoothStep(0f, 1f, k / 0.7f);
            var foam = Mathf.SmoothStep(0f, 1f, (k - 0.45f) / 0.45f);
            rows.Add((lip.Flow * (Back * (k - 1f)) + lift, lip.Across, width, Back * k * StreamDensity, alpha, foam, 0f));
        }
        var texture = Back * StreamDensity;

        // Over the lip: the direction turns from along the water to straight down.
        var down = -lip.Normal;
        var turn = Vector3.Angle(lip.Flow, down) * Mathf.Deg2Rad;
        var arc = BendRadius * turn;
        const int bendRows = 8;
        var p = lift;
        var previous = lip.Flow;
        for (var i = 1; i <= bendRows; i++)
        {
            var k = i / (float)bendRows;
            var tangent = Vector3.Slerp(lip.Flow, down, k);
            var step = arc / bendRows;
            p += (previous + tangent).normalized * step;
            previous = tangent;
            texture += step * Mathf.Lerp(StreamDensity, 1f, k);
            rows.Add((p, Vector3.ProjectOnPlane(lip.Across, tangent).normalized, width, texture, 1f, 1f, 0f));
        }

        // The drop. A big fall turns square-on to the camera over its first metres.
        var fallLength = Mathf.Max(0.5f, length - arc);
        var horizontal = Vector3.ProjectOnPlane(lip.Across, down).normalized;
        var facing = Vector3.Cross(down, Vector3.ProjectOnPlane(toCamera, down)).normalized;
        if (Vector3.Dot(facing, horizontal) < 0f) facing = -facing;
        var fallRows = Mathf.Max(6, Mathf.CeilToInt(fallLength * 2f));
        var top = p;
        for (var i = 1; i <= fallRows; i++)
        {
            var k = i / (float)fallRows;
            var drop = fallLength * k;
            var across = big ? Vector3.Slerp(horizontal, facing, Mathf.SmoothStep(0f, 1f, drop / 4f)).normalized : horizontal;
            var foam = Mathf.Lerp(1f, 0f, Mathf.SmoothStep(0f, 1f, drop / 0.8f));
            var erode = big ? Mathf.Clamp01((k - 0.55f) / 0.45f) : 0f;
            rows.Add((top + down * drop, across, width * (1f - 0.04f * k), texture + drop, 1f, foam, erode));
        }
        bottom = rows[^1].centre;
        var total = rows[^1].texture;

        var vertices = new Vector3[rows.Count * 2];
        var uvs = new Vector2[rows.Count * 2];
        var data = new Vector2[rows.Count * 2];
        var colors = new Color[rows.Count * 2];
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var v = 1f - row.texture / total;
            vertices[i * 2] = row.centre - row.across * (row.width * 0.5f);
            vertices[i * 2 + 1] = row.centre + row.across * (row.width * 0.5f);
            uvs[i * 2] = new Vector2(0f, v);
            uvs[i * 2 + 1] = new Vector2(1f, v);
            data[i * 2] = data[i * 2 + 1] = new Vector2(row.foam, row.erode);
            colors[i * 2] = colors[i * 2 + 1] = new Color(1f, 1f, 1f, row.alpha);
        }
        var triangles = new int[(rows.Count - 1) * 6];
        for (var i = 0; i < rows.Count - 1; i++)
        {
            var a = i * 2;
            triangles[i * 6 + 0] = a; triangles[i * 6 + 1] = a + 2; triangles[i * 6 + 2] = a + 1;
            triangles[i * 6 + 3] = a + 1; triangles[i * 6 + 4] = a + 2; triangles[i * 6 + 5] = a + 3;
        }
        var mesh = new Mesh { vertices = vertices, uv = uvs, uv2 = data, colors = colors, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Small white droplets thrown up from where water lands, falling back and shrinking away.
    static void SetupSplash(GameObject go, Material material, float width, float scale)
    {
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f * scale, 2.2f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        main.gravityModifier = 0.4f;
        main.maxParticles = 40;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = system.emission;
        emission.rateOverTime = 16f;
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 30f;
        shape.radius = width * 0.4f;
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f)));
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    static void SetupMist(GameObject go, Material material, float strength, float scale = 1f)
    {
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = 7f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f * scale, 0.6f * scale);
        main.startSize = new ParticleSystem.MinMaxCurve(4f * scale, 7f * scale);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = system.emission;
        emission.rateOverTime = 5f * strength;
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(4f, 1f, 1.5f) * scale;
        shape.rotation = new Vector3(-90f, 0f, 0f); // emit upwards
        shape.randomDirectionAmount = 0.6f;

        var color = system.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f * Mathf.Sqrt(strength), 0.3f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.4f)));
        var rotation = system.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.maxParticleSize = 2f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    // ---------- clouds, whale, birds ----------

    static void Cloud(Transform parent, string name, Material material, float sx, float sy, float distance,
        float widthFraction, float aspect, float speed, float sway)
    {
        var width = widthFraction * 2f * HalfWidth(distance);
        var slot = Slot(name, parent, out var placeholder, ScreenPoint(sx, sy, distance));
        Primitive(PrimitiveType.Quad, "Puff", placeholder, material, Vector3.zero, Vector3.zero, new Vector3(width, width / aspect, 1f));
        var drift = slot.gameObject.AddComponent<IslandsCloudDrift>();
        Set(drift, "speed", speed);
        Set(drift, "halfSpan", HalfWidth(distance) + width * 0.5f + 2f);
        Set(drift, "swayAmplitude", sway);
        Set(drift, "swayPeriod", 45f + distance * 0.02f);
        Set(drift, "phase", sx * 5f);
    }

    // Upper left, far away. Its path runs from just off the left edge to before the top
    // island; the script fades it in and out at the ends. The model keeps Quaternius' rig in
    // its rest pose: IslandsWhaleGlide swims it procedurally, its strokes driven by the
    // distance it actually covers, so body, flukes and movement stay in step.
    static void BuildWhale(Transform parent, GameObject model)
    {
        const float distance = 400f;
        var length = 0.17f * 2f * HalfWidth(distance);
        var slot = Group("Whale", parent, ScreenPoint(-0.04f, 0.2f, distance));
        var holder = Group("Model", slot);
        var whale = (GameObject)PrefabUtility.InstantiatePrefab(model, holder);
        NoShadows(whale);
        var bones = whale.GetComponentsInChildren<Transform>();
        Transform Bone(string name) => bones.FirstOrDefault(t => t.name == name) ?? throw new System.Exception($"Whale.fbx has no bone '{name}'.");
        // Turn it nose-first along +x, measured from its own head and tail bones; rolled a
        // little towards the camera so the long flippers read in the silhouette.
        var nose = Vector3.ProjectOnPlane(Bone("Head").position - Bone("Tail").position, Vector3.up);
        holder.localRotation = Quaternion.AngleAxis(-12f, Vector3.right) * Quaternion.FromToRotation(nose, Vector3.right);
        holder.localScale = Vector3.one * length;
        foreach (var skin in whale.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;

        var glide = slot.gameObject.AddComponent<IslandsWhaleGlide>();
        var so = new SerializedObject(glide);
        void List(string field, Object[] items)
        {
            var list = so.FindProperty(field);
            list.arraySize = items.Length;
            for (var i = 0; i < items.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
        List("renderers", whale.GetComponentsInChildren<Renderer>());
        List("spine", new Object[] { Bone("Spine2"), Bone("Spine3"), Bone("Spine4"), Bone("Tail") });
        List("flipperLeft", new Object[] { Bone("TopFlipper.L"), Bone("MidFlipper.L") });
        List("flipperRight", new Object[] { Bone("TopFlipper.R"), Bone("MidFlipper.R") });
        so.FindProperty("head").objectReferenceValue = Bone("Head");
        so.ApplyModifiedPropertiesWithoutUndo();
        // ~90 m long: about 2 m/s and a 7 s stroke every 14 m, a slow, heavy swim.
        Set(glide, "travel", 0.42f * 2f * HalfWidth(distance));
        Set(glide, "cruiseSpeed", 2f);
        Set(glide, "strideLength", 14f);
        Set(glide, "heave", 1.4f);
        Set(glide, "startFraction", 0.4f);
    }

    // Four gulls in a loose formation. Each "Gull_i" faces +z (IslandsBirdFlight steers and
    // banks it along the flock's curve); Seagull.fbx comes split into body, inner wings
    // (Wing_A/B, pivot at the shoulder) and outer wings (Tip_A/B, pivot at the wrist), which
    // the script flaps with the tips lagging behind. The gull instances are unpacked so the
    // tips can be re-parented; their meshes and materials still come from the FBX.
    static void BuildBirds(Transform parent, GameObject model)
    {
        const float distance = 80f;
        const float birdLength = 2.4f;
        var halfSpan = HalfWidth(distance) + 10f;
        var slot = Group("Birds", parent, new Vector3(0f, 0f, distance));
        // Formation offsets: x = how far behind the leader along the path, y up, z depth.
        var offsets = new[] { new Vector3(0f, 0f, 0f), new Vector3(-3.4f, -1.2f, 1.5f), new Vector3(-6.2f, 0.7f, -1.2f), new Vector3(-9.5f, -1.6f, 0.8f) };
        var sizes = new[] { 1f, 0.88f, 0.94f, 0.8f };

        var birds = new Transform[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            var bird = Group($"Gull_{i}", slot, offsets[i]);
            // The model faces -z; turn it to face its holder's +z.
            var gull = Instance(model, bird, "Model", Vector3.zero, Quaternion.Euler(0f, 180f, 0f), Vector3.one * (birdLength * sizes[i]));
            // The file keeps the wingtips on the body; hang each one from its inner wing so
            // it follows the shoulder.
            PrefabUtility.UnpackPrefabInstance(gull.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var side in new[] { "A", "B" })
                gull.Find($"Tip_{side}").SetParent(gull.Find($"Wing_{side}"), true);
            birds[i] = bird;
        }

        var flight = slot.gameObject.AddComponent<IslandsBirdFlight>();
        var so = new SerializedObject(flight);
        var list = so.FindProperty("birds");
        list.arraySize = birds.Length;
        for (var i = 0; i < birds.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = birds[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(flight, "halfSpan", halfSpan);
        // Between screen heights 0.10 and 0.24: well above the person's head.
        Set(flight, "heightRange", new Vector2(ScreenPoint(0f, 0.24f, distance).y, ScreenPoint(0f, 0.10f, distance).y));
    }

    // ---------- procedural "paint" ----------
    // ---------- procedural "paint" ----------

    // GLSL-style smoothstep: 0 below edge0, 1 above edge1 (edges may be reversed).
    static float Step(float edge0, float edge1, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge0, edge1, x));

    // Soft-edged disc with a gentle glow around it.
    static Color SunPixel(float u, float v)
    {
        var x = u * 2f - 1f;
        var y = v * 2f - 1f;
        var r = Mathf.Sqrt(x * x + y * y);
        var core = 1f - Step(0.30f, 0.38f, r);
        var glow = Mathf.Exp(-r * r / (2f * 0.3f * 0.3f)) * 0.45f * (1f - Step(0.85f, 1f, r));
        return new Color(1f, 1f, 1f, Mathf.Max(core, glow));
    }

    // Puffs as (x, y, radius); cloud texture space is x 0..aspect, y 0..1.
    static readonly Vector3[] WideCloud =
    {
        new(0.28f, 0.32f, 0.14f), new(0.52f, 0.42f, 0.20f), new(0.82f, 0.52f, 0.24f), new(1.14f, 0.56f, 0.28f),
        new(1.46f, 0.46f, 0.22f), new(1.72f, 0.33f, 0.14f), new(1.00f, 0.32f, 0.24f), new(0.66f, 0.66f, 0.13f),
    };

    static readonly Vector3[] PuffyCloud =
    {
        new(0.24f, 0.36f, 0.13f), new(0.42f, 0.52f, 0.19f), new(0.62f, 0.62f, 0.17f), new(0.78f, 0.40f, 0.14f),
        new(0.52f, 0.36f, 0.20f),
    };

    // Union of round puffs with a soft edge, cut by a flat-ish bottom; white on top, a
    // lilac-peach shade below. Distinct bumps read as "cloud" even after compression.
    static Color CloudPixel(float x, float y, float bottom, Vector3[] puffs)
    {
        var nearest = float.MaxValue;
        foreach (var p in puffs)
        {
            var dx = x - p.x;
            var dy = y - p.y;
            nearest = Mathf.Min(nearest, Mathf.Sqrt(dx * dx + dy * dy) / p.z);
        }
        var alpha = Step(1.12f, 0.85f, nearest) * Step(bottom, bottom + 0.1f, y);
        var shade = Step(bottom, 0.75f, y);
        var color = Color.Lerp(Hex("#ead4dc"), Color.white, shade);
        color.a = alpha;
        return color;
    }

    // Tileable cell noise (distance to the nearest of 5x5 jittered points, 0 at a point, 1
    // far away) in alpha: thresholded, it gives round blobs for the foam edge and the holes.
    static Color CellPixel(float u, float v)
    {
        const int cells = 5;
        var x = u * cells;
        var y = v * cells;
        var nearest = float.MaxValue;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        {
            var cx = Mathf.Floor(x) + dx;
            var cy = Mathf.Floor(y) + dy;
            var wx = ((int)cx % cells + cells) % cells;
            var wy = ((int)cy % cells + cells) % cells;
            var h = Mathf.Sin(wx * 127.1f + wy * 311.7f) * 43758.5453f;
            var jx = 0.2f + 0.6f * (h - Mathf.Floor(h));
            var h2 = Mathf.Sin(wx * 269.5f + wy * 183.3f) * 43758.5453f;
            var jy = 0.2f + 0.6f * (h2 - Mathf.Floor(h2));
            var px = cx + jx - x;
            var py = cy + jy - y;
            nearest = Mathf.Min(nearest, Mathf.Sqrt(px * px + py * py));
        }
        return new Color(1f, 1f, 1f, Mathf.Clamp01(nearest / 0.75f));
    }

    // Vertical streaks that tile along v, soft at the left and right edges.
    static Color StreakPixel(float u, float v)
    {
        var edge = Step(0f, 0.22f, u) * Step(1f, 0.78f, u);
        var a = Mathf.Sin(u * 37f + Mathf.Sin(v * Mathf.PI * 4f + u * 9f) * 1.3f);
        var b = Mathf.Sin(u * 71f - Mathf.Sin(v * Mathf.PI * 2f + u * 5f) * 2f + Mathf.Sin(v * Mathf.PI * 6f) * 0.8f);
        var streaks = 0.55f + 0.25f * a + 0.2f * b;
        return new Color(1f, 1f, 1f, Mathf.Clamp01(edge * (0.45f + 0.55f * streaks)));
    }
}
