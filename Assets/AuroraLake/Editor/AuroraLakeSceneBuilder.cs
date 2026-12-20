using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/AuroraLake.unity: night sky, aurora curtains, snowy mountains, forested
// ridges with fir trees, a few boulders and a still lake that mirrors everything.
// The sky, stars, shooting star, aurora and water are procedural; the landscape uses the real
// models in Art/ (see Assets/AuroraLake/README.md and Art/CREDITS.md). Run again to rebuild.
public static class AuroraLakeSceneBuilder
{
    const string Root = "Assets/AuroraLake";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string RealMaterials = Root + "/Materials";
    const string Art = Root + "/Art";
    const string ScenePath = "Assets/Scenes/AuroraLake.unity";

    const string SnowMassif = Art + "/Mountains/Terrain005_Massif.fbx";
    const string SnowColor = Art + "/Mountains/Terrain005_Color.jpg";
    const string Ridge = Art + "/Mountains/Terrain004_Ridge.fbx";
    const string RidgeShade = Art + "/Mountains/Terrain004_Gray.jpg";
    static readonly string[] Firs = { Art + "/Trees/Fir_A.fbx", Art + "/Trees/Fir_B.fbx", Art + "/Trees/Fir_C.fbx" };
    const string FirTwig = Art + "/Trees/Fir_Twig_RGBA.png";
    const string FirBark = Art + "/Trees/Fir_Bark.jpg";
    const string Rocks = Art + "/Rocks/rock_moss_set_01.fbx";
    const string RockColor = Art + "/Rocks/rock_moss_set_01_diff_1k.jpg";
    const string RockNormal = Art + "/Rocks/rock_moss_set_01_nor_gl_1k.jpg";

    // Camera stands 1.6 m above the lake and looks up 6 degrees, which puts the horizon
    // a bit below the middle of the frame, as in the sketch.
    static readonly Vector3 CameraPosition = new(0f, 1.6f, 0f);

    [MenuItem("Tools/Animated Background/Build Aurora Lake Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- procedural textures and materials (sky, aurora, stars) ----------
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#02050c"), (0.48f, "#0a1a2c"), (0.50f, "#163a5c"), (0.54f, "#0e2440"),
            (0.62f, "#081528"), (0.78f, "#040814"), (1.00f, "#020409")), mipmaps: false);
        var starTexture = SaveTexture(Textures + "/PH_StarDot.png", SoftDot());

        var skyMaterial = UnlitMaterial(Materials + "/PH_SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var auroraMaterial = ShaderMaterial(RealMaterials + "/M_AuroraRibbon.mat", "AnimatedBackground/AuroraRibbon");
        auroraMaterial.SetColor("_EdgeColor", new Color(0.45f, 1.8f, 0.6f));
        auroraMaterial.SetColor("_LowColor", new Color(0.12f, 1.3f, 0.55f));
        auroraMaterial.SetColor("_HighColor", new Color(0.9f, 0.2f, 1.0f));
        auroraMaterial.SetFloat("_Intensity", 0.6f);
        auroraMaterial.SetFloat("_HighGlow", 0.45f);
        auroraMaterial.SetFloat("_RayDensity", 90f);
        auroraMaterial.SetFloat("_RaySpeed", 0.25f);
        auroraMaterial.SetFloat("_RayContrast", 0.55f);
        auroraMaterial.SetFloat("_RaySlant", 0.6f);
        auroraMaterial.SetFloat("_EdgeSoftness", 0.06f);
        auroraMaterial.SetFloat("_Falloff", 4.5f);
        var starMaterial = AdditiveMaterial(Materials + "/PH_Star.mat", starTexture, Color.white);
        var shootingMaterial = AdditiveMaterial(Materials + "/PH_ShootingStar.mat", starTexture, Hex("#ffffff", 2f));

        var waterMaterial = ShaderMaterial(RealMaterials + "/M_LakeWater.mat", "AnimatedBackground/PlanarReflectionWater");
        waterMaterial.SetColor("_BaseColor", Hex("#03070f"));
        waterMaterial.SetColor("_ReflectionTint", Hex("#b8d0ff"));
        waterMaterial.SetFloat("_ReflectionStrength", 0.55f);

        // ---------- real assets: import settings and URP materials ----------
        var snowMaterial = LitMaterial(RealMaterials + "/M_MountainSnow.mat", Hex("#7484aa"), 0.25f,
            texture: ImportTexture(SnowColor));
        var ridgeMaterial = LitMaterial(RealMaterials + "/M_MountainForest.mat", Hex("#2c3a48"), 0.05f,
            texture: ImportTexture(RidgeShade));
        var barkMaterial = LitMaterial(RealMaterials + "/M_FirBark.mat", Hex("#3a3634"), 0.1f,
            texture: ImportTexture(FirBark));
        var twigMaterial = CutoutMaterial(LitMaterial(RealMaterials + "/M_FirTwig.mat", Hex("#34443f"), 0.1f,
            texture: ImportTexture(FirTwig, preserveCoverage: true)));
        var rockMaterial = LitMaterial(RealMaterials + "/M_ShoreRock.mat", Hex("#6c7486"), 0.25f,
            texture: ImportTexture(RockColor));
        rockMaterial.SetTexture("_BumpMap", ImportTexture(RockNormal, normalMap: true));
        BaseShaderGUI.SetMaterialKeywords(rockMaterial);
        EditorUtility.SetDirty(rockMaterial);

        var snowModel = ImportModel(SnowMassif, ("Terrain005_Massif_Mat", snowMaterial));
        var ridgeModel = ImportModel(Ridge, ("Terrain004_Ridge_Mat", ridgeMaterial));
        var firModels = new GameObject[Firs.Length];
        for (var i = 0; i < Firs.Length; i++)
            firModels[i] = ImportModel(Firs[i], ("FirBark", barkMaterial), ("FirTwig", twigMaterial));
        var rockModel = ImportModel(Rocks, ("rock_moss_set_01", rockMaterial));

        var profile = VolumeProfileAsset(Root + "/Settings/AuroraLakeVolume.asset", p => DefaultPost(p, 0.8f, 1.2f, 0.25f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = OutputCamera(rendering, CameraPosition, new Vector3(-3f, 0f, 0f), 48f, Hex("#040814"), farClip: 30000f);
        // No camera motion: the webcam cut-out sits on top, and any drift breaks the illusion.
        GlobalVolume(rendering, profile);
        // Low moon on the right rakes across the snow; a faint green fill from the aurora
        // (ahead, high in the sky) catches the tops of the slopes.
        DirectionalLight(rendering, "Moonlight", Hex("#9fb4ff"), 0.42f, new Vector3(14f, -62f, 0f));
        DirectionalLight(rendering, "AuroraFill", Hex("#46ffb0"), 0.12f, new Vector3(35f, 185f, 0f));
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Hex("#0e1a2c");

        // ---------- sky ----------
        var sky = Group("Sky");
        Slot("SkyDome", sky, out var domePlaceholder, CameraPosition);
        Primitive(PrimitiveType.Sphere, "Dome", domePlaceholder, skyMaterial, Vector3.zero, Vector3.zero, Vector3.one * 40000f); // radius 20 km, so the aurora can sit at realistic distances

        var stars = new GameObject("StarField");
        stars.transform.SetParent(sky, false);
        stars.transform.localPosition = CameraPosition;
        SetupStarParticles(stars, starMaterial);
        stars.AddComponent<StarField>();

        BuildShootingStar(sky, shootingMaterial);

        // ---------- aurora ----------
        var aurora = Group("Aurora");
        // Bands stay inside the sky dome (radius 1000). Seen from below, the bright lower edge of
        // each band draws a curve across the sky: near stretches climb out of the top of the frame,
        // far ones sink towards the horizon, as in wide-angle photos.
        // Distances are large (km) so perspective does what it does in photos: the far arcs sit low
        // on the horizon with long thin rays, the nearer ones climb out of the top of the frame.
        // Every band runs mostly sideways: a band pointing at the camera is seen edge-on and
        // turns into a pillar.
        // Main show: a wavy arc a few km away (points laid out by azimuth and distance), its bright lower edge between ~4 and 8 degrees.
        Curtain(aurora, "Ribbon_Main", auroraMaterial, new Vector2[]
            {
                new(-3289f, 1197f), new(-3196f, 2877f), new(-1534f, 3146f), new(-324f, 3083f), new(895f, 3590f), new(2293f, 3399f), new(2785f, 1950f), new(2801f, 751f),
            },
            baseHeight: 300f, height: 1500f, wobble: 220f, cycles: 3f, tint: new Color(1f, 1f, 1f), seed: 0f, segments: 900);
        // A fainter, bluer band nearer and higher, crossing the top of the frame.
        Curtain(aurora, "Ribbon_High", auroraMaterial, new Vector2[]
            {
                new(-2161f, 787f), new(-1607f, 1915f), new(-603f, 2837f), new(605f, 2426f), new(1478f, 1762f), new(1973f, 718f),
            },
            baseHeight: 650f, height: 1000f, wobble: 120f, cycles: 1.6f, tint: new Color(0.3f, 0.4f, 0.65f), seed: 11f, segments: 600);
        // A low arc on the far horizon, glowing in the gap above the middle peak.
        Curtain(aurora, "Ribbon_Low", auroraMaterial, new Vector2[]
            {
                new(-5000f, 9000f), new(-1500f, 11000f), new(2000f, 10500f), new(5500f, 8000f),
            },
            baseHeight: 450f, height: 1400f, wobble: 250f, cycles: 2f, tint: new Color(0.8f, 1f, 0.8f), seed: 23f, segments: 500);

        // ---------- landscape ----------
        // Distances keep every mountain in front of the aurora curtains (z >= 410), whose
        // lower edge they hide. The middle stays low, behind the person.
        var landscape = Group("Landscape");
        var back = ModelSlot("Mountains_Back", landscape);
        Place(snowModel, back, "Massif_Left", new Vector3(-150f, -13f, 315f), 8f, new Vector3(300f, 92f, 150f));
        Place(snowModel, back, "Massif_Right", new Vector3(165f, -12f, 300f), 172f, new Vector3(300f, 84f, 150f));
        Place(snowModel, back, "Massif_Middle", new Vector3(10f, -26f, 350f), 95f, new Vector3(260f, 56f, 110f));

        var front = ModelSlot("Mountains_Front", landscape);
        Place(ridgeModel, front, "Ridge_Left", new Vector3(-118f, -11f, 175f), 8f, new Vector3(190f, 92f, 90f));
        Place(ridgeModel, front, "Ridge_Right", new Vector3(130f, -18f, 195f), 172f, new Vector3(180f, 90f, 90f));
        Place(ridgeModel, front, "Bank_Left", new Vector3(-52f, -14f, 78f), 75f, new Vector3(60f, 62f, 60f));
        Place(ridgeModel, front, "Bank_Right", new Vector3(60f, -15f, 96f), 250f, new Vector3(60f, 62f, 60f));

        var forest = ModelSlot("Forest", landscape);
        PlantForest(forest, firModels, landscape);

        var rocks = ModelSlot("ShoreRocks", landscape);
        PlaceRocks(rockModel, rocks);

        var lake = Slot("Lake", landscape, out var lakePlaceholder);
        var water = Primitive(PrimitiveType.Plane, "Water", lakePlaceholder, waterMaterial,
            new Vector3(0f, 0f, 380f), Vector3.zero, new Vector3(160f, 1f, 80f));
        water.layer = 4; // Water: left out of the reflection
        var reflection = water.AddComponent<PlanarReflection>();
        Set(reflection, "sourceCamera", camera);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- real-asset helpers ----------

    // A slot whose content is a real model: the slot keeps its name, the asset goes under "Model".
    static Transform ModelSlot(string name, Transform parent)
    {
        var slot = Group(name, parent);
        Group("Model", slot);
        return slot;
    }

    static GameObject Place(GameObject model, Transform slot, string name, Vector3 position, float yaw, Vector3 scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = name;
        go.transform.SetParent(slot.Find("Model"), false);
        go.transform.localPosition = position;
        go.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
        go.transform.localScale = scale;
        foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        return go;
    }

    // Firs along the waterline of the ridges and banks, denser at the sides, none in the
    // middle of the frame. Trees sit on the terrain (raycast against temporary colliders).
    static void PlantForest(Transform slot, GameObject[] firs, Transform landscape)
    {
        var colliders = new List<MeshCollider>();
        foreach (var filter in landscape.GetComponentsInChildren<MeshFilter>())
            colliders.Add(filter.gameObject.AddComponent<MeshCollider>());
        Physics.SyncTransforms();

        var random = new System.Random(7);
        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);
        var planted = 0;

        // Far ridges: a fringe of trees just above the waterline, thinning upslope.
        for (var x = -170f; x <= 170f; x += Range(2f, 4.5f))
        {
            if (Mathf.Abs(x) < 30f) continue;
            for (var z = 130f; z < 300f; z += 2f)
            {
                if (!Ground(x, z, out var y) || y < 0.4f) continue;
                Plant(firs, slot, random, new Vector3(x + Range(-2f, 2f), y - 0.6f, z + Range(0f, 6f)), Range(0.5f, 0.85f), planted++);
                for (var k = 0; k < 3; k++)
                {
                    var climb = z + Range(8f, 45f);
                    if (Ground(x + Range(-3f, 3f), climb, out var y2) && y2 > 0.4f && y2 < 16f && random.NextDouble() < 0.7)
                        Plant(firs, slot, random, new Vector3(x + Range(-3f, 3f), y2 - 0.6f, climb), Range(0.45f, 0.75f), planted++);
                }
                break;
            }
        }

        // Near banks at the frame edges: taller trees that frame the lake.
        for (var i = 0; i < 90; i++)
        {
            var left = i % 2 == 0;
            var x = left ? Range(-85f, -24f) : Range(32f, 92f);
            var z = left ? Range(50f, 108f) : Range(68f, 126f);
            if (!Ground(x, z, out var y) || y < 0.3f) continue;
            Plant(firs, slot, random, new Vector3(x, y - 0.8f, z), Range(0.8f, 1.3f), planted++);
        }

        foreach (var c in colliders) Object.DestroyImmediate(c);
    }

    static bool Ground(float x, float z, out float y)
    {
        y = 0f;
        if (!Physics.Raycast(new Vector3(x, 400f, z), Vector3.down, out var hit, 800f)) return false;
        y = hit.point.y;
        return true;
    }

    static void Plant(GameObject[] firs, Transform slot, System.Random random, Vector3 position, float scale, int index)
    {
        var model = firs[random.Next(firs.Length)];
        var yaw = (float)random.NextDouble() * 360f;
        var tree = Place(model, slot, $"Fir_{index:000}", position, yaw, Vector3.one * scale);
        tree.transform.localEulerAngles = new Vector3(Mathf.Lerp(-2f, 2f, (float)random.NextDouble()), yaw, 0f);
    }

    // Moss boulders half sunk in the water in the two lower corners, clear of the person.
    static void PlaceRocks(GameObject model, Transform slot)
    {
        var set = Place(model, slot, "rock_moss_set_01", Vector3.zero, 0f, Vector3.one);
        var layout = new Dictionary<string, (Vector3 position, float yaw, float scale)>
        {
            ["rock01"] = (new Vector3(-10.5f, -0.55f, 17f), 40f, 1.9f),
            ["rock04"] = (new Vector3(-14.5f, -0.7f, 23f), 120f, 2.4f),
            ["rock03"] = (new Vector3(-7.4f, -0.35f, 14.5f), 200f, 0.9f),
            ["rock05"] = (new Vector3(12f, -0.55f, 19f), 300f, 1.8f),
            ["rock06"] = (new Vector3(16.5f, -0.7f, 26f), 15f, 2.5f),
            ["rock02"] = (new Vector3(9f, -0.45f, 15.5f), 90f, 0.8f),
        };
        foreach (Transform rock in set.transform)
        {
            var key = rock.name.Substring(rock.name.Length - 6);
            if (!layout.TryGetValue(key, out var p)) { rock.gameObject.SetActive(false); continue; }
            rock.localPosition = p.position;
            rock.localEulerAngles = new Vector3(rock.localEulerAngles.x, p.yaw, rock.localEulerAngles.z);
            rock.localScale *= p.scale; // the FBX children carry the cm->m factor
        }
    }

    static Texture2D ImportTexture(string path, bool normalMap = false, bool preserveCoverage = false)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.maxTextureSize != 1024 || importer.mipMapsPreserveCoverage != preserveCoverage
            || (preserveCoverage && !importer.alphaIsTransparency))
        {
            importer.textureType = type;
            importer.maxTextureSize = 1024;
            importer.mipMapsPreserveCoverage = preserveCoverage;
            importer.alphaTestReferenceValue = 0.5f;
            if (preserveCoverage) importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // Model import: no cameras/lights/animation, and the FBX's materials remapped to our URP ones.
    static GameObject ImportModel(string path, params (string name, Material material)[] remaps)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        var changed = false;
        if (importer.importCameras || importer.importLights || importer.importAnimation
            || importer.animationType != ModelImporterAnimationType.None
            || importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
        {
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            changed = true;
        }
        var map = importer.GetExternalObjectMap();
        foreach (var (name, material) in remaps)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
            if (map.TryGetValue(id, out var current) && current == material) continue;
            importer.AddRemap(id, material);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    // Alpha-tested, two-sided (fir needle cards).
    static Material CutoutMaterial(Material material)
    {
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.SetFloat("_Cull", 0f);
        material.enableInstancing = true;
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- procedural parts ----------

    static void SetupStarParticles(GameObject go, Material material)
    {
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startSpeed = 0f;
        main.startLifetime = 100000f;
        main.maxParticles = 1000;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.maxParticleSize = 1f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    static void BuildShootingStar(Transform parent, Material material)
    {
        var go = new GameObject("ShootingStar");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = CameraPosition;
        var mover = new GameObject("Streak");
        mover.transform.SetParent(go.transform, false);

        var trail = mover.AddComponent<TrailRenderer>();
        trail.sharedMaterial = material;
        trail.time = 0.35f;
        trail.minVertexDistance = 2f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 3f), new Keyframe(1f, 0f));
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Hex("#bfe0ff"), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;

        var head = Primitive(PrimitiveType.Sphere, "Head", mover.transform, material, Vector3.zero, Vector3.zero, Vector3.one * 4f);
        var star = mover.AddComponent<ShootingStar>();
        Set(star, "trail", trail);
        Set(star, "head", head.transform);
    }

    static void Curtain(Transform parent, string name, Material material, Vector2[] path,
        float baseHeight, float height, float wobble, float cycles, Color tint, float seed, int segments)
    {
        // The slot itself is the band: AuroraCurtain rebuilds its mesh every frame.
        var slot = Group(name, parent);
        var renderer = slot.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        var curtain = slot.gameObject.AddComponent<AuroraCurtain>();
        var serialized = new SerializedObject(curtain);
        var points = serialized.FindProperty("path");
        points.arraySize = path.Length;
        for (var i = 0; i < path.Length; i++)
            points.GetArrayElementAtIndex(i).vector2Value = path[i];
        serialized.FindProperty("segments").intValue = segments;
        serialized.FindProperty("baseHeight").floatValue = baseHeight;
        serialized.FindProperty("height").floatValue = height;
        serialized.FindProperty("wobble").floatValue = wobble;
        serialized.FindProperty("wobbleCycles").floatValue = cycles;
        serialized.FindProperty("tint").colorValue = tint;
        serialized.FindProperty("seed").floatValue = seed;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        curtain.Pose(0f);
    }
}
