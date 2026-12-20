using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static BackgroundSceneKit;

// Builds Assets/Scenes/Underwater.unity: open water lit from the surface, god rays, rocks,
// coral and sand at the bottom corners, kelp at both edges, bubbles, two fish schools and a
// jellyfish. Every model is a real asset from Assets/Underwater/Art (see Art/CREDITS.md),
// instantiated as the "Model" child of its slot; the builder also sets their import
// settings and remaps their materials to the URP materials it creates here. Water, rays,
// bubbles and caustics stay procedural. See Assets/Underwater/README.md; run again to
// rebuild from scratch.
// The model fields are set at the start of every Build() and only read during it.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UnderwaterSceneBuilder
{
    const string Root = "Assets/Underwater";
    const string Art = Root + "/Art";
    const string ArtMaterials = Root + "/Materials";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/Underwater.unity";

    // Camera floats 2 m over the sand and looks up a little, so most of the frame is water
    // and the floor only shows in the bottom corners, beside the person.
    static readonly Vector3 CameraPosition = new(0f, 2f, 0f);
    const float CameraPitch = -8f;
    const float FieldOfView = 45f;

    // Water color at the horizon: fog color and the backdrop gradient meet here, so
    // anything far away fades into the water instead of into a flat band.
    const string HorizonWater = "#083650";

    // Real models, by role.
    static GameObject _sand, _boulder, _rockRound, _rockSlab, _kelp, _seaweed, _tubeCoral, _branchCoral, _anemone,
        _starfish, _clownfish, _blueTang, _jellyfish;
    static Material _tentacleMaterial, _oralArmMaterial;

    [MenuItem("Tools/Animated Background/Build Underwater Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- procedural textures (effects that stay procedural) ----------
        // Backdrop gradient, v = 0 looking down, v = 1 looking up (see LowSin/HighSin below).
        var waterTexture = SaveTexture(Root + "/Materials/T_WaterGradient.png", VerticalGradient(4, 256,
            (0.00f, "#041a2b"), (0.30f, "#062a40"), (0.36f, HorizonWater), (0.42f, "#093b57"), (0.72f, "#0e5a78"), (1.00f, "#127392")), mipmaps: false);
        var rayTexture = SaveTexture(Textures + "/PH_LightRay.png", Procedural(64, 256, RayPixel));
        var bubbleTexture = SaveTexture(Textures + "/PH_Bubble.png", Procedural(64, 64, BubblePixel));
        var glowTexture = SaveTexture(Textures + "/PH_SoftGlow.png", SoftDot(64, 0.3f));
        var causticsTexture = SaveTexture(Textures + "/PH_Caustics.png", Caustics(256, 17), wrap: TextureWrapMode.Repeat);

        var backdropMaterial = ShaderMaterial(Root + "/Materials/M_WaterBackdrop.mat", "AnimatedBackground/UnderwaterBackdrop");
        backdropMaterial.SetTexture("_BaseMap", waterTexture);
        backdropMaterial.SetColor("_BaseColor", Color.white);
        backdropMaterial.SetFloat("_LowSin", -0.3f);
        backdropMaterial.SetFloat("_HighSin", 0.55f);
        var jellyGlow = AdditiveMaterial(Materials + "/PH_JellyGlow.mat", glowTexture, WithAlpha(Hex("#f2a6ff", 1f), 0.3f));
        var rayMaterial = AdditiveMaterial(Materials + "/PH_LightRay.mat", rayTexture, Color.white);
        var bubbleMaterial = AdditiveMaterial(Materials + "/PH_Bubble.mat", bubbleTexture, WithAlpha(Hex("#cdefff"), 0.8f));

        ImportArt();

        var profile = VolumeProfileAsset(Root + "/Settings/UnderwaterVolume.asset", p => DefaultPost(p, 0.9f, 0.7f, 0.3f));

        // ---------- water: fog and ambient ----------
        RenderSettings.skybox = null;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Hex(HorizonWater);
        RenderSettings.fogStartDistance = 2f;
        RenderSettings.fogEndDistance = 45f;
        // Light from the surface above, dark from the depths below.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#2a7f9c");
        RenderSettings.ambientEquatorColor = Hex("#0c4560");
        RenderSettings.ambientGroundColor = Hex("#041a2b");

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = OutputCamera(rendering, CameraPosition, new Vector3(CameraPitch, 0f, 0f), FieldOfView, Hex(HorizonWater));
        // No camera motion: the webcam cut-out sits on top, and any drift breaks the illusion.
        GlobalVolume(rendering, profile);

        // Cool light from the surface, slanting like the rays. Its cookie is the caustics pattern.
        var sun = DirectionalLight(rendering, "Sunlight", Hex("#b8ecff"), 1.6f, new Vector3(62f, 55f, 0f));
        sun.cookie = causticsTexture;
        var sunData = sun.GetUniversalAdditionalLightData();
        sunData.lightCookieSize = new Vector2(11f, 11f);
        sun.gameObject.AddComponent<CausticsCookie>();
        RenderSettings.sun = sun;

        // ---------- water volume ----------
        var water = Group("Water");
        var backdrop = Slot("Backdrop", water, out var backdropPlaceholder, CameraPosition);
        Primitive(PrimitiveType.Sphere, "Dome", backdropPlaceholder, backdropMaterial, Vector3.zero, Vector3.zero, Vector3.one * 900f);
        BuildLightRays(water, rayMaterial);

        // ---------- seabed ----------
        var seabed = Group("Seabed");
        // Rippled sand with low dunes further back (the mesh is flat near the camera).
        var floor = Group("SandFloor", seabed);
        Instance(_sand, floor, "Model", Vector3.zero, Vector3.zero, Vector3.one);

        // (model, position, euler, scale in metres: the rock models are 1 m across).
        Rocks(seabed, "Rocks_Left", new[]
        {
            Rock(_boulder, -6.7f, -0.35f, 8.9f, 0f, 20f, 0f, 4.4f, 4.0f, 4.2f),
            Rock(_rockRound, -4.5f, -0.25f, 7.9f, 0f, -35f, 0f, 2.3f, 2.0f, 2.3f),
            Rock(_rockSlab, -8.3f, -0.4f, 10.8f, 0f, 70f, 8f, 4.2f, 9f, 4.2f),
            Rock(_boulder, -9.4f, -0.3f, 8.2f, 0f, 150f, 0f, 3.2f, 3.6f, 3.2f),
            Rock(_rockRound, -3.6f, -0.15f, 9.8f, 0f, 60f, 0f, 1.1f, 1.0f, 1.1f),
        });
        Rocks(seabed, "Rocks_Right", new[]
        {
            Rock(_boulder, 6.5f, -0.35f, 9.1f, 0f, -150f, 0f, 4.0f, 3.6f, 4.0f),
            Rock(_rockRound, 4.4f, -0.2f, 7.9f, 0f, 25f, 0f, 2.0f, 1.7f, 2.0f),
            Rock(_rockSlab, 8.2f, -0.4f, 10.9f, 0f, -60f, -6f, 4.4f, 8f, 4.4f),
            Rock(_boulder, 9.4f, -0.3f, 8.6f, 0f, 40f, 0f, 3.4f, 3.8f, 3.4f),
        });
        // Far rocks sink into the fog and give the floor some depth.
        Rocks(seabed, "Rocks_Far", new[]
        {
            Rock(_boulder, -16f, -0.6f, 26f, 0f, 10f, 0f, 10f, 8f, 9f),
            Rock(_rockSlab, -12.5f, -0.4f, 28.5f, 0f, 80f, 0f, 6f, 16f, 6f),
            Rock(_boulder, 17f, -0.6f, 30f, 0f, -120f, 0f, 11f, 9f, 10f),
            Rock(_rockRound, 11f, -0.3f, 27f, 0f, 0f, 0f, 5f, 4f, 5f),
        });

        // Coral, anemones, starfish and seaweed clumps around the corner rocks: the colour in the frame.
        Reef(seabed, "Reef_Left", new[]
        {
            Rock(_tubeCoral, -5.0f, -0.45f, 10.6f, 0f, 30f, 0f, 1.7f, 1.7f, 1.7f),
            Rock(_tubeCoral, -7.0f, 1.3f, 9.0f, 0f, -40f, 0f, 1.0f, 1.0f, 1.0f),
            Rock(_anemone, -3.7f, 0.25f, 9.2f, 0f, 0f, 0f, 1.0f, 1.0f, 1.0f),
            Rock(_branchCoral, -9.2f, 0.9f, 10.4f, 0f, 120f, 0f, 1.6f, 1.6f, 1.6f),
            Rock(_seaweed, -7.6f, 0f, 12.0f, 0f, 0f, 0f, 1.6f, 1.8f, 1.6f),
            Rock(_seaweed, -4.1f, 0f, 12.2f, 0f, 70f, 0f, 1.2f, 1.4f, 1.2f),
            Rock(_starfish, -3.0f, 0.04f, 9.0f, -12f, 20f, 0f, 1.4f, 1.4f, 1.4f),
        });
        Reef(seabed, "Reef_Right", new[]
        {
            Rock(_branchCoral, 4.9f, 0f, 10.4f, 0f, -20f, 0f, 1.8f, 1.8f, 1.8f),
            Rock(_tubeCoral, 3.9f, -0.3f, 9.1f, 0f, 80f, 0f, 1.0f, 1.0f, 1.0f),
            Rock(_anemone, 6.8f, 0f, 11.8f, 0f, 0f, 0f, 1.2f, 1.2f, 1.2f),
            Rock(_anemone, 6.0f, 1.45f, 9.0f, 0f, 40f, 0f, 0.8f, 0.8f, 0.8f),
            Rock(_seaweed, 8.4f, 0f, 12.6f, 0f, 200f, 0f, 1.7f, 1.9f, 1.7f),
            Rock(_seaweed, 3.6f, 0f, 11.6f, 0f, 30f, 0f, 1.1f, 1.2f, 1.1f),
            Rock(_starfish, 3.2f, 0.04f, 8.9f, -12f, -50f, 0f, 1.2f, 1.2f, 1.2f),
        });

        // ---------- kelp ----------
        var kelp = Group("Kelp");
        var kelpA = KelpMaterial("M_KelpA", "#3f9a5c");
        var kelpB = KelpMaterial("M_KelpB", "#6a9f45");
        // (name, base, height, lean in degrees, seed)
        KelpStalk(kelp, "Kelp_L1", new Vector3(-6.4f, 1.6f, 9.2f), 9.4f, 6f, 0.0f, kelpA);
        KelpStalk(kelp, "Kelp_L2", new Vector3(-5f, 0f, 11.5f), 10.8f, -5f, 1.7f, kelpB);
        KelpStalk(kelp, "Kelp_L3", new Vector3(-8.4f, 0f, 12.5f), 11.7f, 4f, 3.1f, kelpA);
        KelpStalk(kelp, "Kelp_L4", new Vector3(-6.2f, 0f, 15.5f), 12.3f, -3f, 4.4f, kelpB);
        KelpStalk(kelp, "Kelp_R1", new Vector3(6f, 1.4f, 9.6f), 9.4f, -6f, 0.9f, kelpB);
        KelpStalk(kelp, "Kelp_R2", new Vector3(7.8f, 0f, 12f), 11.7f, 5f, 2.5f, kelpA);
        KelpStalk(kelp, "Kelp_R3", new Vector3(5.4f, 0f, 14f), 11.4f, -4f, 5.2f, kelpA);
        // Background kelp, mostly fog.
        KelpStalk(kelp, "Kelp_FarL", new Vector3(-13f, 0f, 24f), 17.6f, 3f, 6.3f, kelpA);
        KelpStalk(kelp, "Kelp_FarR", new Vector3(12.5f, 0f, 25f), 17.6f, -3f, 7.7f, kelpB);

        // ---------- life ----------
        var life = Group("Life");
        BuildBubbles(life, bubbleMaterial);
        // Orange school: clownfish, near, above the person's head, left -> right.
        FishSchoolSlot(life, "FishSchool_Orange", _clownfish, new Vector3(0f, 6.8f, 12f), direction: 1f, count: 12, length: 0.62f,
            spread: new Vector3(2.6f, 0.9f, 1.6f), seed: 4, pathLength: 26f,
            speed: new Vector2(1.0f, 1.3f), interval: new Vector2(14f, 26f), firstDelay: 2f, heightJitter: 0.5f);
        // Blue school: blue tangs, smaller, far in the fog, right -> left.
        FishSchoolSlot(life, "FishSchool_Blue", _blueTang, new Vector3(0f, 11f, 28f), direction: -1f, count: 18, length: 0.5f,
            spread: new Vector3(3.5f, 1.2f, 2.5f), seed: 9, pathLength: 52f,
            speed: new Vector2(0.9f, 1.1f), interval: new Vector2(15f, 30f), firstDelay: 5f, heightJitter: 1f);
        BuildJellyfish(life, new Vector3(5.3f, 4.6f, 11f), jellyGlow);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- real assets: import settings and URP materials ----------

    static void ImportArt()
    {
        // Sand floor: ambientCG Ground055S (colour with its AO baked in + normal map), tinted to the water.
        var sand = LitTextured("M_Sand", "#86aeb0", 0.1f, Tex(Art + "/Seabed/T_SandColor.jpg"),
            Tex(Art + "/Seabed/T_SandNormal.jpg", normalMap: true), 1.2f, new Vector2(2.5f, 2.5f));
        _sand = Model(Art + "/Seabed/SandFloor.fbx", ("SandFloor", sand));

        // Rocks: Poly Haven scans, darkened and pushed towards blue-green like algae-covered reef rock.
        _boulder = RockModel("boulder_01", "#c4dcd6");
        _rockRound = RockModel("rock_07", "#c4dcd2");
        _rockSlab = RockModel("rock_09", "#b4d0cc");

        // Kelp stalk (rigged by the conversion script with Joint_00..07) and seaweed clumps.
        _kelp = Model(Art + "/Kelp/Kelp.fbx", ("Kelp_Palette", KelpMaterial("M_KelpA", "#3f9a5c")));
        var seaweed = LitTextured("M_SeaweedClump", "#b8e6a4", 0.25f, Tex(Art + "/Kelp/T_SeaweedClump.png"), null, 0f, Vector2.one, emission: 0.15f);
        _seaweed = Model(Art + "/Kelp/SeaweedClump.fbx", ("SeaweedClump_None", seaweed));

        // Coral: low-poly, flat colours; a little emission keeps them colourful under the blue light.
        var tube = Lit("M_TubeCoral", "#ffb43a", 0.3f, emission: 0.22f);
        var tubeBase = Lit("M_TubeCoralBase", "#b49a84", 0.2f);
        _tubeCoral = Model(Art + "/Coral/TubeCoral.fbx", ("TubeCoral_mat13", tube), ("TubeCoral_mat20", tubeBase));
        var branch = LitTextured("M_BranchCoral", "#ffffff", 0.3f, Tex(Art + "/Coral/T_BranchCoral.png"), null, 0f, Vector2.one, emission: 0.2f);
        _branchCoral = Model(Art + "/Coral/BranchCoral.fbx", ("BranchCoral_None", branch));
        var anemone = LitTextured("M_Anemone", "#f4c4ff", 0.35f, Tex(Art + "/Coral/T_Anemone.png"), null, 0f, Vector2.one, emission: 0.3f);
        _anemone = Model(Art + "/Coral/Anemone.fbx", ("Anemone_Mat", anemone));
        _starfish = Model(Art + "/Coral/Starfish.fbx",
            ("Starfish_lambert2SG", LitTextured("M_StarfishWhite", "#ffffff", 0.3f, Tex(Art + "/Coral/T_StarfishWhite.png"), null, 0f, Vector2.one, emission: 0.15f)),
            ("Starfish_lambert3SG", LitTextured("M_StarfishAqua", "#ffffff", 0.3f, Tex(Art + "/Coral/T_StarfishAqua.png"), null, 0f, Vector2.one, emission: 0.15f)),
            ("Starfish_lambert4SG", LitTextured("M_StarfishOrange", "#ffffff", 0.3f, Tex(Art + "/Coral/T_StarfishOrange.png"), null, 0f, Vector2.one, emission: 0.15f)));

        // Fish (Quaternius, rigged with a looping swim clip). Saturated colours with some glow so they
        // read as orange / blue through the cool light and the fog instead of washing out to peach.
        _clownfish = Model(Art + "/Fish/Clownfish.fbx", true,
            ("Clownfish_Body", Lit("M_ClownfishBody", "#ff5a00", 0.45f, emission: 0.45f, emissionHex: "#ff4a00")),
            ("Clownfish_Stripes", Lit("M_ClownfishStripes", "#f4f1ea", 0.45f, emission: 0.3f, emissionHex: "#cfe6ff")),
            ("Clownfish_Outline", Lit("M_ClownfishOutline", "#151515", 0.3f)));
        _blueTang = Model(Art + "/Fish/BlueTang.fbx", true,
            ("BlueTang_Body", Lit("M_BlueTangBody", "#2f6dff", 0.45f, emission: 0.45f, emissionHex: "#3d86ff")),
            ("BlueTang_Front", Lit("M_BlueTangFront", "#7dc4ff", 0.45f, emission: 0.4f, emissionHex: "#7dc4ff")),
            ("BlueTang_Fins", Lit("M_BlueTangFins", "#ffd84a", 0.4f, emission: 0.35f, emissionHex: "#ffd84a")));

        // Jellyfish (Poly by Google): translucent bell, glowing stripes, tentacles and oral arms.
        // Only the bell is a mesh (dome, ribs, skirt); tentacles and oral arms are simulated ropes.
        _jellyfish = Model(Art + "/Jellyfish/JellyBell.fbx",
            ("JellyBell_Mat", TransparentUnlitMaterial(ArtMaterials + "/M_JellyBell.mat", WithAlpha(Hex("#f7a6e6"), 0.42f))),
            ("JellyBell_Mat_1", AdditiveMaterial(ArtMaterials + "/M_JellyStripes.mat", null, WithAlpha(Hex("#ff4fc8", 1.2f), 0.6f))),
            ("JellyBell_Mat_2", AdditiveMaterial(ArtMaterials + "/M_JellyInner.mat", null, WithAlpha(Hex("#ffc8ee"), 0.14f))));
        // JellyfishBell deforms a copy of the mesh at runtime: it must be readable.
        var bellImporter = (ModelImporter)AssetImporter.GetAtPath(Art + "/Jellyfish/JellyBell.fbx");
        if (!bellImporter.isReadable)
        {
            bellImporter.isReadable = true;
            bellImporter.SaveAndReimport();
        }
        _tentacleMaterial = AdditiveMaterial(ArtMaterials + "/M_JellyTentacle.mat", null, WithAlpha(Hex("#ff7ad6", 1.3f), 0.55f));
        _oralArmMaterial = AdditiveMaterial(ArtMaterials + "/M_JellyOralArm.mat", null, WithAlpha(Hex("#ffc4ec"), 0.22f));
    }

    static GameObject RockModel(string id, string tint)
    {
        var material = LitTextured("M_" + id, tint, 0.15f, Tex($"{Art}/Rocks/{id}_diff_1k.jpg"),
            Tex($"{Art}/Rocks/{id}_nor_gl_1k.jpg", normalMap: true), 1f, Vector2.one, emission: 0.22f);
        return Model($"{Art}/Rocks/{id}.fbx", (id, material));
    }

    // The kelp model's palette texture maps its leaves to near-black: plain colour reads better.
    static Material KelpMaterial(string name, string tint) => Lit(name, tint, 0.35f, emission: 0.12f);

    static Material Lit(string name, string hex, float smoothness, float emission = 0f, string emissionHex = null)
        => LitMaterial($"{ArtMaterials}/{name}.mat", Hex(hex), smoothness, 0f, Hex(emissionHex ?? hex), emission);

    // URP Lit with a base map, an optional normal map and tiling; emission tints by the base map.
    static Material LitTextured(string name, string hex, float smoothness, Texture2D baseMap, Texture2D normalMap,
        float normalScale, Vector2 tiling, float emission = 0f, CullMode cull = CullMode.Back)
    {
        var material = LitMaterial($"{ArtMaterials}/{name}.mat", Hex(hex), smoothness, 0f, Hex(hex), emission, baseMap);
        material.SetTextureScale("_BaseMap", tiling);
        material.SetTexture("_BumpMap", normalMap);
        material.SetFloat("_BumpScale", normalScale);
        if (emission > 0f) material.SetTexture("_EmissionMap", baseMap);
        material.SetFloat("_Cull", (float)cull);
        material.doubleSidedGI = cull == CullMode.Off;
        BaseShaderGUI.SetMaterialKeywords(material);
        if (normalMap != null) material.EnableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(material);
        return material;
    }

    static Texture2D Tex(string path, bool normalMap = false)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new System.Exception($"Missing texture {path}");
        var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.maxTextureSize > 1024)
        {
            importer.textureType = type;
            importer.maxTextureSize = Mathf.Min(importer.maxTextureSize, 1024);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static GameObject Model(string path, params (string source, Material material)[] remaps) => Model(path, false, remaps);

    // Sets a model's import settings (legacy looping animation for the fish, no animation
    // otherwise) and maps each of its embedded materials, by name, to one of ours.
    static GameObject Model(string path, bool animated, params (string source, Material material)[] remaps)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new System.Exception($"Missing model {path}");
        var changed = false;
        // The static FBXs were exported with Blender's "Apply Transform", so their root carries no
        // axis-conversion rotation and Instance() can set the root's rotation freely.
        if (importer.importCameras || importer.importLights || importer.bakeAxisConversion)
        {
            importer.importCameras = false;
            importer.importLights = false;
            importer.bakeAxisConversion = false;
            changed = true;
        }
        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription
            || importer.materialLocation != ModelImporterMaterialLocation.InPrefab)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            changed = true;
        }
        var animationType = animated ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
        if (importer.animationType != animationType || importer.importAnimation != animated)
        {
            importer.animationType = animationType;
            importer.importAnimation = animated;
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
        changed = false;
        if (animated)
        {
            var clips = importer.clipAnimations.Length > 0 ? importer.clipAnimations : importer.defaultClipAnimations;
            var loopChanged = importer.clipAnimations.Length == 0;
            foreach (var clip in clips)
            {
                if (clip.wrapMode == WrapMode.Loop && clip.loopTime) continue;
                clip.wrapMode = WrapMode.Loop;
                clip.loopTime = true;
                loopChanged = true;
            }
            if (loopChanged)
            {
                importer.clipAnimations = clips;
                changed = true;
            }
        }
        var map = importer.GetExternalObjectMap();
        foreach (var (source, material) in remaps)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), source);
            if (map.TryGetValue(id, out var current) && current == material) continue;
            importer.AddRemap(id, material);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        // A material that kept its imported (non-remapped) version means a name changed in the FBX.
        var ours = new HashSet<Material>();
        foreach (var (_, material) in remaps) ours.Add(material);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        foreach (var material in renderer.sharedMaterials)
            if (!ours.Contains(material))
                Debug.LogWarning($"{path}: material '{(material ? material.name : "null")}' on {renderer.name} is not remapped to a URP material.");
        return model;
    }

    static Transform Instance(GameObject model, Transform parent, string name, Vector3 position, Vector3 euler, Vector3 scale)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        go.name = name;
        go.transform.localPosition = position;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        return go.transform;
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            var found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    // ---------- builders ----------

    // Each ray is a pivot high above the frame with a long additive quad hanging below it,
    // tilted so the rays slant down to the right like the sunlight. The pivots sit at
    // RaySurface, well above the top of the frame (about 25 m up at the rays' distance, with
    // the camera drift), so a ray never shows where it starts; only its soft lower end is seen.
    const float RaySurface = 36f;

    static void BuildLightRays(Transform parent, Material material)
    {
        var slot = Slot("LightRays", parent, out var placeholder, new Vector3(0f, RaySurface, 0f));
        // (x, z, width, length) as designed for pivots at y = 22; each ray is lengthened and its
        // pivot moved along the tilt so its lower end stays exactly where it was.
        const float designedTop = 22f;
        var rays = new[]
        {
            new Vector4(-24f, 34f, 5f, 34f), new Vector4(-16f, 30f, 3f, 30f), new Vector4(-10f, 38f, 6f, 36f),
            new Vector4(-3f, 32f, 2.5f, 22f), new Vector4(4f, 36f, 5f, 23f), new Vector4(11f, 30f, 3.5f, 30f),
            new Vector4(18f, 38f, 6f, 36f),
        };
        for (var i = 0; i < rays.Length; i++)
        {
            var r = rays[i];
            var tilt = 14f + (i % 3) * 3f;
            var extra = (RaySurface - designedTop) / Mathf.Cos(tilt * Mathf.Deg2Rad);
            var length = r.w + extra;
            var x = r.x - extra * Mathf.Sin(tilt * Mathf.Deg2Rad);
            var pivot = Group($"Ray_{i:00}", placeholder, new Vector3(x, 0f, r.y));
            pivot.localEulerAngles = new Vector3(0f, 0f, tilt);
            Primitive(PrimitiveType.Quad, "Shaft", pivot, material, new Vector3(0f, -length * 0.5f, 0f), Vector3.zero, new Vector3(r.z, length, 1f));
        }
        var pulse = slot.gameObject.AddComponent<LightRayPulse>();
        Set(pulse, "rayRoot", placeholder);
        Set(pulse, "tint", WithAlpha(Hex("#bfefff"), 0.32f));
    }

    static (GameObject model, Vector3 position, Vector3 euler, Vector3 scale) Rock(GameObject model,
        float x, float y, float z, float ex, float ey, float ez, float sx, float sy, float sz)
        => (model, new Vector3(x, y, z), new Vector3(ex, ey, ez), new Vector3(sx, sy, sz));

    // A slot whose "Model" child holds several instances (rock pile, reef patch).
    static void Rocks(Transform parent, string name, (GameObject model, Vector3 position, Vector3 euler, Vector3 scale)[] pieces)
        => Reef(parent, name, pieces);

    static void Reef(Transform parent, string name, (GameObject model, Vector3 position, Vector3 euler, Vector3 scale)[] pieces)
    {
        var slot = Group(name, parent);
        var model = Group("Model", slot);
        for (var i = 0; i < pieces.Length; i++)
            Instance(pieces[i].model, model, $"{pieces[i].model.name}_{i:00}", pieces[i].position, pieces[i].euler, pieces[i].scale);
    }

    // A rigged kelp stalk (12 m model, bones Joint_00..07): KelpSway on the slot bends its bones.
    static void KelpStalk(Transform parent, string name, Vector3 basePosition, float height, float lean, float seed, Material material)
    {
        var slot = Group(name, parent, basePosition);
        var s = height / 12f;
        var yaw = Mathf.Repeat(seed * 97f, 360f);
        var model = Instance(_kelp, slot, "Model", Vector3.zero, Vector3.zero, new Vector3(s, s, s));
        // Lean the whole stalk a little, and turn it so each one shows its leaves at a different angle.
        model.localRotation = Quaternion.Euler(0f, 0f, lean) * Quaternion.Euler(0f, yaw, 0f);
        foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            renderer.sharedMaterial = material;
            renderer.updateWhenOffscreen = true;
        }
        var joints = new List<Transform>();
        for (var i = 0; ; i++)
        {
            var joint = FindDeep(model, $"Joint_{i:00}");
            if (joint == null) break;
            joints.Add(joint);
        }
        if (joints.Count == 0) Debug.LogError($"{name}: kelp model has no Joint_xx bones");
        var sway = slot.gameObject.AddComponent<KelpSway>();
        SetArray(sway, "joints", joints.ToArray());
        Set(sway, "seed", seed);
        Set(sway, "period", 6.5f + seed % 2.5f);
        Set(sway, "bendDegrees", 4.5f);
        Set(sway, "lagPerJoint", 0.45f);
    }

    static void BuildBubbles(Transform parent, Material material)
    {
        var go = new GameObject("Bubbles");
        go.transform.SetParent(parent, false);
        var vents = new[]
        {
            new Vector3(-6.3f, 1.8f, 8.6f), new Vector3(-4.6f, 0.6f, 7.8f), new Vector3(-7.6f, 0.2f, 12f), new Vector3(-5.2f, 0f, 13f),
            new Vector3(6f, 1.6f, 8.9f), new Vector3(7.6f, 0.3f, 11.5f), new Vector3(4.8f, 0.2f, 12.5f),
        };
        var ventTransforms = new Transform[vents.Length];
        for (var i = 0; i < vents.Length; i++) ventTransforms[i] = Group($"Vent_{i:00}", go.transform, vents[i]);

        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startSpeed = 0f;
        main.startLifetime = 14f;
        main.maxParticles = 400;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        // Gentle side-to-side wobble while rising.
        var noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.15f;
        noise.quality = ParticleSystemNoiseQuality.Low;

        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        var color = system.colorOverLifetime;
        color.enabled = true;
        color.color = new ParticleSystem.MinMaxGradient(fade);
        // Bubbles grow a little as they rise.
        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(1f, 1.3f)));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        var bubbles = go.AddComponent<UnderwaterBubbles>();
        SetArray(bubbles, "vents", ventTransforms);
    }

    // Fish are laid out in an ellipsoid under the slot's "Model" child (FishSchool's fishRoot);
    // FishSchool keeps those offsets and turns each Fish_xx to +-X. Inside each Fish_xx the
    // model is turned so its head (bone "Face") points to +Z and scaled to `length` metres.
    static void FishSchoolSlot(Transform parent, string name, GameObject fishModel, Vector3 position, float direction, int count,
        float length, Vector3 spread, int seed, float pathLength, Vector2 speed, Vector2 interval, float firstDelay, float heightJitter)
    {
        var slot = Group(name, parent, position);
        var root = Group("Model", slot);
        var random = new System.Random(seed);
        float Next() => (float)random.NextDouble() * 2f - 1f;

        // Head direction (bone "Face" minus bone "Tail") and body length of the model, from the bind pose.
        var probe = Instance(fishModel, null, "Probe", Vector3.zero, Vector3.zero, Vector3.one);
        var head = probe.InverseTransformPoint(FindDeep(probe, "Face").position);
        var tail = probe.InverseTransformPoint(FindDeep(probe, "Tail").position);
        var forward = head - tail;
        forward.y = 0f;
        var facing = Quaternion.Inverse(Quaternion.LookRotation(forward.normalized, Vector3.up));
        Object.DestroyImmediate(probe.gameObject);
        // Face..Tail bones span about 1/1.55 of the body (measured on both models, tail fin included).
        var modelLength = (head - tail).magnitude * 1.55f;
        Debug.Log($"{name}: model forward {forward}, length {modelLength}");

        for (var i = 0; i < count; i++)
        {
            Vector3 offset;
            do offset = new Vector3(Next(), Next(), Next());
            while (offset.sqrMagnitude > 1f);
            var fish = Group($"Fish_{i:00}", root, Vector3.Scale(offset, spread));
            var s = length / modelLength * (0.85f + 0.3f * (float)random.NextDouble());
            var model = Instance(fishModel, fish, "Model", Vector3.zero, Vector3.zero, Vector3.one * s);
            model.localRotation = facing;
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>()) renderer.updateWhenOffscreen = true;
        }

        var school = slot.gameObject.AddComponent<FishSchool>();
        Set(school, "fishRoot", root);
        Set(school, "direction", direction);
        Set(school, "pathLength", pathLength);
        Set(school, "speedRange", speed);
        Set(school, "intervalRange", interval);
        Set(school, "firstDelay", firstDelay);
        Set(school, "heightJitter", new Vector2(-heightJitter, heightJitter));
        Set(school, "seed", seed);
        // The models beat their tails (swim clip); keep only a slow, small yaw on top.
        Set(school, "wiggleDegrees", 3f);
        Set(school, "wiggleFrequency", 0.35f);
    }

    // Bell model (pulsed by JellyfishBell) + rope tentacles and oral arms (JellyfishTentacles),
    // all driven by the swim cycle of JellyfishDrift on the slot.
    static void BuildJellyfish(Transform parent, Vector3 position, Material glow)
    {
        var slot = Group("Jellyfish", parent, position);
        // Model origin = centre of the dome's base; the bell is 1.3 m wide and 0.64 m tall.
        var model = Instance(_jellyfish, slot, "Model", Vector3.zero, new Vector3(0f, 30f, 0f), Vector3.one);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>())
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        // Soft additive halo behind the bell so it glows through the water (and feeds bloom).
        Primitive(PrimitiveType.Quad, "Glow", slot, glow, new Vector3(0f, 0.25f, 0.4f), Vector3.zero, Vector3.one * 2.4f);

        var drift = slot.gameObject.AddComponent<JellyfishDrift>();
        var bell = slot.gameObject.AddComponent<JellyfishBell>();
        var bellMesh = model.GetComponentInChildren<MeshFilter>();
        Set(bell, "bellMesh", bellMesh);
        Set(bell, "drift", drift);

        // Anchors in the bell mesh's local space: thin tentacles around the margin, four frilly
        // oral arms from the centre underneath.
        var tentacles = Group("Tentacles", slot);
        var lines = new List<LineRenderer>();
        var anchors = new List<Vector3>();
        var lengths = new List<float>();
        var random = new System.Random(21);
        const int tentacleCount = 16;
        for (var i = 0; i < tentacleCount; i++)
        {
            var a = (i + 0.5f) / tentacleCount * Mathf.PI * 2f;
            anchors.Add(new Vector3(Mathf.Cos(a) * 0.58f, -0.13f, Mathf.Sin(a) * 0.58f));
            lengths.Add(1.7f + 1.0f * (float)random.NextDouble());
            lines.Add(Rope(tentacles, $"Tentacle_{i:00}", _tentacleMaterial, 0.022f, 0.006f));
        }
        for (var i = 0; i < 4; i++)
        {
            var a = (i + 0.25f) / 4f * Mathf.PI * 2f;
            anchors.Add(new Vector3(Mathf.Cos(a) * 0.09f, -0.02f, Mathf.Sin(a) * 0.09f));
            lengths.Add(1.0f + 0.35f * (float)random.NextDouble());
            lines.Add(Rope(tentacles, $"OralArm_{i}", _oralArmMaterial, 0.16f, 0.035f));
        }
        // Hang them straight down in the saved scene; the simulation takes over in Play mode.
        var space = bellMesh.transform;
        for (var i = 0; i < lines.Count; i++)
        {
            var top = space.TransformPoint(anchors[i]);
            var positions = new Vector3[16];
            for (var k = 0; k < positions.Length; k++) positions[k] = top + Vector3.down * (lengths[i] * k / (positions.Length - 1));
            lines[i].positionCount = positions.Length;
            lines[i].SetPositions(positions);
        }
        var sim = slot.gameObject.AddComponent<JellyfishTentacles>();
        Set(sim, "bell", bell);
        SetArray(sim, "lines", lines.ToArray());
        var so = new SerializedObject(sim);
        var anchorsProp = so.FindProperty("anchors");
        var lengthsProp = so.FindProperty("lengths");
        anchorsProp.arraySize = anchors.Count;
        lengthsProp.arraySize = lengths.Count;
        for (var i = 0; i < anchors.Count; i++)
        {
            anchorsProp.GetArrayElementAtIndex(i).vector3Value = anchors[i];
            lengthsProp.GetArrayElementAtIndex(i).floatValue = lengths[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(sim, "points", 16);
    }

    // A camera-facing tapered line with a fading tip, simulated by JellyfishTentacles.
    static LineRenderer Rope(Transform parent, string name, Material material, float rootWidth, float tipWidth)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.widthCurve = new AnimationCurve(new Keyframe(0f, rootWidth), new Keyframe(0.3f, rootWidth * 0.8f), new Keyframe(1f, tipWidth));
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
        line.colorGradient = fade;
        return line;
    }

    // ---------- procedural textures ----------

    // Soft across, with a few faint streaks inside; full strength in the top 40% (above the
    // frame), fading softly to nothing at the bottom.
    static Color RayPixel(float u, float v)
    {
        var across = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 2f);
        var streaks = 0.75f + 0.25f * Mathf.Sin(u * Mathf.PI * 6f + 0.8f);
        var along = Mathf.Pow(Mathf.Clamp01(v / 0.6f), 1.8f);
        return new Color(1f, 1f, 1f, across * streaks * along);
    }

    // Thin bright rim, a faint fill and a highlight at the top left.
    static Color BubblePixel(float u, float v)
    {
        var x = u * 2f - 1f;
        var y = v * 2f - 1f;
        var r = Mathf.Sqrt(x * x + y * y);
        if (r >= 1f) return new Color(1f, 1f, 1f, 0f);
        var ring = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.1f, 2f));
        var fill = 0.15f * (1f - r);
        var hx = x + 0.35f;
        var hy = y - 0.35f;
        var highlight = 0.9f * Mathf.Exp(-(hx * hx + hy * hy) / (2f * 0.12f * 0.12f));
        return new Color(1f, 1f, 1f, Mathf.Clamp01(ring + fill + highlight));
    }

    // Tileable caustics: bright lines along the edges of a jittered cell pattern (distance
    // to the second-nearest point minus the nearest). Two layers of different cell sizes and
    // a wavy warp keep it from reading as tiles; a mid-grey floor means the cookie only
    // modulates the light instead of blacking it out.
    static Texture2D Caustics(int size, int seed)
    {
        var fine = CellPoints(7, seed);
        var coarse = CellPoints(4, seed + 1);
        return Procedural(size, size, (u, v) =>
        {
            // Integer frequencies keep the warp (and so the texture) tileable.
            var wu = u + 0.035f * Mathf.Sin(v * Mathf.PI * 2f * 2f) + 0.02f * Mathf.Sin(v * Mathf.PI * 2f * 5f + 1f);
            var wv = v + 0.035f * Mathf.Sin(u * Mathf.PI * 2f * 3f + 2f) + 0.02f * Mathf.Sin(u * Mathf.PI * 2f * 4f);
            var line = 0.7f * CellEdge(fine, wu, wv, 0.09f) + 0.45f * CellEdge(coarse, wu + 0.31f, wv + 0.17f, 0.06f);
            var value = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(line));
            return new Color(value, value, value, 1f);
        });
    }

    static Vector2[,] CellPoints(int cells, int seed)
    {
        var random = new System.Random(seed);
        var points = new Vector2[cells, cells];
        for (var i = 0; i < cells; i++)
        for (var j = 0; j < cells; j++)
            points[i, j] = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
        return points;
    }

    // 1 on the borders between cells, falling off to 0 inside them (width = sigma, in cells).
    static float CellEdge(Vector2[,] points, float u, float v, float sigma)
    {
        var cells = points.GetLength(0);
        var p = new Vector2(u * cells, v * cells);
        var cx = Mathf.FloorToInt(p.x);
        var cy = Mathf.FloorToInt(p.y);
        float f1 = 9f, f2 = 9f;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        {
            var gx = cx + dx;
            var gy = cy + dy;
            var jitter = points[(gx % cells + cells) % cells, (gy % cells + cells) % cells];
            var d = (new Vector2(gx, gy) + jitter - p).magnitude;
            if (d < f1) { f2 = f1; f1 = d; }
            else if (d < f2) f2 = d;
        }
        var edge = f2 - f1;
        return Mathf.Exp(-edge * edge / (2f * sigma * sigma));
    }

    // ---------- helpers the kit doesn't have ----------

    static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    static void SetArray(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field) ?? throw new System.ArgumentException($"{target.GetType().Name} has no serialized field '{field}'");
        p.arraySize = values.Length;
        for (var i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
