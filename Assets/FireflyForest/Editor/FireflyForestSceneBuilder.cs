using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/FireflyForest.unity: a forest clearing at night under the moon.
// Depth comes from tree layers (far, mid, near) that slide against each other as the
// camera sways, fog bands drifting between them and fireflies in the clearing. The trees,
// undergrowth and ground use the real assets in Art/ (see Art/CREDITS.md and the README);
// sky gradient, fog, moon halo and firefly glow are procedural and generated here.
// Run again to rebuild from scratch.
public static class FireflyForestSceneBuilder
{
    const string Root = "Assets/FireflyForest";
    const string Models = Root + "/Art/Models";
    const string ArtTextures = Root + "/Art/Textures";
    const string Materials = Root + "/Materials";
    const string Generated = Root + "/Generated";
    const string ScenePath = "Assets/Scenes/FireflyForest.unity";

    // Eye height 1.6 m, looking up 6 degrees: the ground line ends up around 2/3 down the
    // frame, near the person's head, and the sky and moon get the upper half.
    static readonly Vector3 CameraPosition = new(0f, 1.6f, 0f);

    static readonly string[] Pines = { "Pine_1", "Pine_2", "Pine_3", "Pine_4", "Pine_5" };
    const string PineBark = "FF_PineBark";
    const string PineLeaves = "FF_PineLeaves";

    [MenuItem("Tools/Animated Background/Build Firefly Forest Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- generated textures (procedural effects) ----------
        // Sphere UVs: v = 0.5 is the horizon, so the stops cover roughly 0 to 30 degrees up.
        var skyTexture = SaveTexture(Generated + "/SkyGradient.png", VerticalGradient(4, 1024,
            (0.00f, "#14403f"), (0.50f, "#14403f"), (0.53f, "#123a3c"), (0.58f, "#0f2c34"),
            (0.64f, "#0b1d29"), (0.70f, "#0a1824"), (1.00f, "#0a1824")), mipmaps: false);
        var moonTexture = SaveTexture(Generated + "/Moon.png", MoonTexture(512));
        var fogTexture = SaveTexture(Generated + "/FogBand.png", Procedural(512, 128, FogPixel), wrap: TextureWrapMode.Repeat);
        var fireflyTexture = SaveTexture(Generated + "/FireflyGlow.png", Procedural(64, 64, FireflyPixel));

        var skyMaterial = UnlitMaterial(Generated + "/SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var moonMaterial = AdditiveMaterial(Generated + "/Moon.mat", moonTexture, Color.white);
        var fogFar = FogMaterial(Generated + "/FogFar.mat", fogTexture, 0.16f, 3f);
        var fogMid = FogMaterial(Generated + "/FogMid.mat", fogTexture, 0.07f, 1.5f);
        var fogNear = FogMaterial(Generated + "/FogNear.mat", fogTexture, 0.06f, 1f);
        var fireflyMaterial = AdditiveMaterial(Generated + "/Firefly.mat", fireflyTexture, Hex("#ffffff", 1.15f)); // subtle: only the peak of a blink touches the bloom

        // ---------- real assets ----------
        var barkTex = ArtTexture("Bark_NormalTree.png");
        var barkNormal = ArtTexture("Bark_NormalTree_Normal.png", normalMap: true);
        var pineLeafTex = ArtTexture("Leaf_Pine_C.png", cutout: true, wrap: TextureWrapMode.Clamp);
        // Every pine is imported with the near (fully lit) materials; the far and mid
        // layers swap them (see Recolor) for flatter versions whose emission is the moonlit
        // fog between them and the camera, while the texture keeps some shape inside.
        // Near materials are the darkest in the scene: nothing stands between them and the
        // camera, so they read as near-silhouettes with only the moon catching their edges.
        // (Dark albedo matters for the double-sided needles too: the moon is behind them, so
        // their back faces are lit and a bright tint turns the whole crown pale.)
        var bark = Lit(PineBark, Hex("#3b3734"), barkTex, barkNormal);
        var leaves = Lit(PineLeaves, Hex("#1e3532"), pineLeafTex, cutout: true, emission: Hex("#030c0d"));
        var farBark = Lit("FF_TreesFar_Bark", Hex("#202a28"), barkTex, emission: Hex("#163f40"));
        var farLeaves = Lit("FF_TreesFar_Leaves", Hex("#2e4a47"), pineLeafTex, cutout: true, emission: Hex("#174445"));
        var midBark = Lit("FF_TreesMid_Bark", Hex("#2e3230"), barkTex, barkNormal, emission: Hex("#0b2729"));
        var midLeaves = Lit("FF_TreesMid_Leaves", Hex("#41605a"), pineLeafTex, cutout: true, emission: Hex("#0c2c2e"));

        var deadBark = Lit("FF_DeadTreeBark", Hex("#3b3734"), ArtTexture("Bark_DeadTree.png"), ArtTexture("Bark_DeadTree_Normal.png", normalMap: true));
        var fern = Lit("FF_Fern", Hex("#3c564d"), ArtTexture("Fern_Leaves.png", cutout: true, wrap: TextureWrapMode.Clamp), cutout: true);
        var bush = Lit("FF_Bush", Hex("#304a44"), ArtTexture("Bush_Leaves.png", cutout: true, wrap: TextureWrapMode.Clamp), cutout: true);
        var grass = Lit("FF_Grass", Hex("#3c5444"), ArtTexture("Grass_Short.png", wrap: TextureWrapMode.Clamp), cutout: true);
        var grassWispy = Lit("FF_GrassWispy", Hex("#2c4436"), cutout: false);
        // Faintly glowing caps: a little bioluminescence next to the fireflies.
        var mushroomTex = ArtTexture("Mushrooms.png", wrap: TextureWrapMode.Clamp);
        var mushrooms = Lit("FF_Mushrooms", Hex("#5f6c68"), mushroomTex, emission: Hex("#9fd8c0"), emissionStrength: 0.22f, emissionMap: mushroomTex);
        var stone = Lit("FF_Stone", Hex("#3b4442"), smoothness: 0.15f);
        var stoneDark = Lit("FF_StoneDark", Hex("#1f2a2e"), smoothness: 0.15f);
        var wood = Lit("FF_Wood", Hex("#2a1a16"));
        var moss = Lit("FF_Moss", Hex("#1d2f17"));
        var mossDark = Lit("FF_MossDark", Hex("#0f1a0c"));
        var capTop = Lit("FF_LogMushroomTop", Hex("#2a201c"));
        var capBottom = Lit("FF_LogMushroomBottom", Hex("#6a4f48"), emission: Hex("#9fd8c0"), emissionStrength: 0.15f);
        var groundMaterial = Lit("FF_ForestFloor", Hex("#58716c"),
            ArtTexture("forest_leaves_04_diff_1k.jpg"), ArtTexture("forest_leaves_04_nor_gl_1k.jpg", normalMap: true), tiling: Vector2.one);

        var pineAssets = new GameObject[Pines.Length];
        for (var i = 0; i < Pines.Length; i++)
            pineAssets[i] = ModelAsset(Pines[i], ("Bark_NormalTree", bark), ("Leaves_Pine", leaves));
        var deadTree = ModelAsset("DeadTree", ("Bark_DeadTree", deadBark));
        var fernAsset = ModelAsset("Fern", ("Leaves", fern));
        var bushAsset = ModelAsset("Bush", ("Texture_Leaves", bush));
        var grassAsset = ModelAsset("Grass_Short", ("Grass", grass));
        var grassWispyAsset = ModelAsset("Grass_Wispy", ("Grass", grassWispy));
        var mushroomAsset = ModelAsset("Mushrooms", ("Mushrooms", mushrooms));
        var rockAsset = ModelAsset("Rocks", ("Stone_Dark", stoneDark));
        var pebbleAsset = ModelAsset("Pebbles", ("Stone", stone));
        var stumpAsset = ModelAsset("Stump", ("Wood", wood), ("Green", moss));
        var logAsset = ModelAsset("Log", ("Wood", wood), ("Green", moss), ("DarkGreen", mossDark),
            ("Mushroom_Top", capTop), ("Mushroom_Bottom", capBottom));

        var profile = VolumeProfileAsset(Root + "/Settings/FireflyForestVolume.asset", p => DefaultPost(p, 0.85f, 1.4f, 0.3f));

        // Flat, dark teal ambient: Lit surfaces stay in the palette instead of picking up
        // the default grey skybox ambient.
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Hex("#0c2226");
        RenderSettings.skybox = null;

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        // No camera motion: the webcam cut-out sits on top, and any drift breaks the illusion.
        var camera = OutputCamera(rendering, CameraPosition, new Vector3(-6f, 0f, 0f), 40f, Hex("#0a1824"));
        GlobalVolume(rendering, profile);
        // Comes from the moon (upper right, behind the trees): rims the near trunks and
        // boughs and catches the tops of the undergrowth.
        DirectionalLight(rendering, "Moonlight", Hex("#bfe3d6"), 0.6f, new Vector3(18f, -140f, 0f));

        // ---------- sky ----------
        var sky = Group("Sky");
        var dome = ModelGroup("SkyDome", sky, CameraPosition);
        Primitive(PrimitiveType.Sphere, "Dome", dome, skyMaterial, Vector3.zero, Vector3.zero, Vector3.one * 2000f);

        // Upper right of the frame, well away from the person's head. The quad faces the
        // camera; the disc fills the inner 30% of it, the rest is halo.
        var moon = ModelGroup("Moon", sky, new Vector3(113f, 127f, 362f));
        Primitive(PrimitiveType.Quad, "Disc", moon, moonMaterial, Vector3.zero, new Vector3(-18.3f, 17.3f, 0f), Vector3.one * 72f);

        // ---------- forest layers (back to front) ----------
        var forest = Group("Forest");
        var groundMesh = GroundMesh(Generated + "/ForestGround.asset");
        var ground = ModelGroup("Ground", forest);
        var floor = new GameObject("Floor", typeof(MeshFilter), typeof(MeshRenderer));
        floor.transform.SetParent(ground, false);
        floor.GetComponent<MeshFilter>().sharedMesh = groundMesh;
        var floorRenderer = floor.GetComponent<MeshRenderer>();
        floorRenderer.sharedMaterial = groundMaterial;
        floorRenderer.shadowCastingMode = ShadowCastingMode.Off;
        floorRenderer.receiveShadows = false;

        FarTrees(forest, pineAssets, farBark, farLeaves);
        MidTrees(forest, pineAssets, midBark, midLeaves);
        NearTrees(forest, pineAssets, deadTree);
        Undergrowth(forest, fernAsset, bushAsset, grassAsset, grassWispyAsset, mushroomAsset, rockAsset, pebbleAsset, stumpAsset, logAsset);

        // ---------- fog (between the layers) ----------
        var fog = Group("Fog");
        // Each sheet's transparent bottom edge rests on the floor, so the floor never cuts
        // a visible line through it.
        FogBand(fog, "FogBand_Far", fogFar, new Vector3(0f, 7f, 95f), new Vector2(420f, 14f), 0.0035f, 3f);
        // The mid sheet starts 1.3 m up: the camera sees the floor behind the person under
        // it, so the clearing keeps its texture instead of turning into a flat grey band.
        FogBand(fog, "FogBand_Mid", fogMid, new Vector3(0f, 4.8f, 30f), new Vector2(170f, 7f), -0.005f, 11f);
        // Same for the near sheet: it drifts at head height, over the floor, not on it.
        FogBand(fog, "FogBand_Near", fogNear, new Vector3(0f, 2.5f, 14f), new Vector2(70f, 3f), 0.007f, 19f);

        // ---------- fireflies ----------
        var fireflies = new GameObject("Fireflies");
        SetupFireflyParticles(fireflies, fireflyMaterial);
        var swarm = fireflies.AddComponent<ForestFireflies>();
        Set(swarm, "view", camera);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- layers ----------

    // Dense row of conifers on the horizon, a bit lower behind the person so the clearing
    // reads as open.
    static void FarTrees(Transform parent, GameObject[] pines, Material bark, Material leaves)
    {
        var model = ModelGroup("Trees_Far", parent);
        var random = new System.Random(4);
        float Next() => (float)random.NextDouble();
        var i = 0;
        // Two staggered rows: a taller back row fills the gaps between the front row's crowns.
        for (var row = 0; row < 2; row++)
        {
            var x = -140f + row * 2.5f;
            while (x < 140f)
            {
                var clearing = Mathf.SmoothStep(0.7f, 1f, Mathf.Abs(x) / 55f);
                var height = (row == 0 ? Mathf.Lerp(14f, 24f, Next()) : Mathf.Lerp(10f, 20f, Next())) * clearing;
                var z = row == 0 ? 130f + Next() * 14f : 114f + Next() * 10f;
                var tree = Tree(model, $"Tree_{i++:00}", pines[random.Next(pines.Length)], new Vector3(x, 0f, z), height, Next() * 360f, 0.75f);
                Recolor(tree, bark, leaves);
                x += Mathf.Lerp(4f, 7.5f, Next());
            }
        }
    }

    // Fewer, taller trees on both sides; the middle stays open so the far layer and fog
    // show through the clearing behind the person.
    static void MidTrees(Transform parent, GameObject[] pines, Material bark, Material leaves)
    {
        var model = ModelGroup("Trees_Mid", parent);
        var trees = new[]
        {
            // x, z, height, pine
            new Vector4(-38f, 52f, 23f, 0), new Vector4(-29f, 46f, 19f, 3),
            new Vector4(-20.5f, 54f, 21f, 2), new Vector4(-12.5f, 60f, 15f, 4),
            new Vector4(13f, 58f, 16f, 1), new Vector4(21f, 47f, 20f, 2),
            new Vector4(30f, 55f, 24f, 0), new Vector4(40f, 49f, 21f, 3),
        };
        for (var i = 0; i < trees.Length; i++)
        {
            var t = trees[i];
            var tree = Tree(model, $"Tree_{i:00}", pines[(int)t.w], new Vector3(t.x, 0f, t.y), t.z, 47f * i, 0.8f);
            Recolor(tree, bark, leaves);
        }
    }

    // Big pines right at the frame edges (their trunks and lowest boughs frame the shot),
    // a dead tree whose bare branches reach in on the right, and two young firs between
    // them and the mid layer. All fully lit: the moon rims them from behind.
    static void NearTrees(Transform parent, GameObject[] pines, GameObject deadTree)
    {
        var model = ModelGroup("Trees_Near", parent);
        Tree(model, "Pine_Left", pines[0], new Vector3(-7.4f, 0f, 9f), 17f, 200f, 1f);
        Tree(model, "Pine_LeftBack", pines[2], new Vector3(-10.5f, 0f, 19f), 11f, 30f, 0.9f);
        Tree(model, "DeadTree_Right", deadTree, new Vector3(6.2f, 0f, 10f), 12f, 250f, 1f);
        Tree(model, "Pine_Right", pines[4], new Vector3(9.6f, 0f, 13f), 15f, 120f, 1f);
        Tree(model, "Fir_Right", pines[1], new Vector3(12.5f, 0f, 22f), 9.5f, 75f, 0.85f);
    }

    // Ferns, grass, mushrooms, rocks, a stump and a log at the sides of the clearing; the
    // centre bottom (behind the person) stays open floor.
    static void Undergrowth(Transform parent, GameObject fern, GameObject bush, GameObject grass, GameObject grassWispy,
        GameObject mushrooms, GameObject rock, GameObject pebbles, GameObject stump, GameObject log)
    {
        var model = ModelGroup("Undergrowth", parent);
        // asset, x, z, size (metres, see Prop), yaw
        Prop(model, "Fern_L1", fern, -4.6f, 8.5f, 2.3f, 20f);
        Prop(model, "Fern_L2", fern, -6.2f, 12f, 2f, 140f);
        Prop(model, "Fern_L3", fern, -8.8f, 15.5f, 2.3f, 260f);
        Prop(model, "Fern_L4", fern, -3.4f, 13.5f, 1.6f, 300f);
        Prop(model, "Fern_R1", fern, 4.8f, 9f, 2.2f, 80f);
        Prop(model, "Fern_R2", fern, 8.4f, 14f, 2.5f, 200f);
        Prop(model, "Fern_R3", fern, 3.6f, 15.5f, 1.6f, 20f);
        Prop(model, "Bush_L", bush, -11.5f, 22f, 2.6f, 0f);
        Prop(model, "Bush_R", bush, 10.5f, 17.5f, 2.2f, 90f);
        Prop(model, "Bush_Mid", bush, -15f, 30f, 3f, 45f);
        Prop(model, "Bush_R2", bush, 15f, 29f, 3f, 200f);
        Prop(model, "Fern_L5", fern, -12f, 25f, 2.6f, 75f);
        Prop(model, "Fern_R4", fern, 11.5f, 23.5f, 2.6f, 310f);
        Prop(model, "Stump_L", stump, -4.2f, 11f, 1.9f, 60f);
        Prop(model, "Log_R", log, 4.8f, 13f, 3.6f, 135f);
        Prop(model, "Mushrooms_L", mushrooms, -3.2f, 9.6f, 0.9f, 10f);
        Prop(model, "Mushrooms_R", mushrooms, 3.9f, 11.5f, 0.7f, 210f);
        Prop(model, "Mushrooms_Log", mushrooms, 5.6f, 12.2f, 0.6f, 120f);
        Prop(model, "Rock_L", rock, -5.6f, 10.4f, 1.6f, 30f);
        Prop(model, "Rock_R", rock, 7.4f, 12.2f, 1.7f, 250f);
        Prop(model, "Pebbles_R", pebbles, 3.6f, 9.6f, 0.6f, 0f);
        Prop(model, "Pebbles_L", pebbles, -7.2f, 18f, 0.8f, 160f);
        var random = new System.Random(9);
        float Next() => (float)random.NextDouble();
        for (var i = 0; i < 40; i++)
        {
            // Two strips along the sides of the clearing, thinning out towards the centre.
            var side = i % 2 == 0 ? -1f : 1f;
            var x = side * Mathf.Lerp(2.6f, 12f, Next() * Next());
            var z = Mathf.Lerp(7.5f, 26f, Next());
            if (Mathf.Abs(x) < 3.5f && z < 14f) x = side * (3.5f + Next());
            var wispy = Next() < 0.4f;
            Prop(model, $"Grass_{i:00}", wispy ? grassWispy : grass, x, z, wispy ? Mathf.Lerp(0.7f, 1.2f, Next()) : Mathf.Lerp(0.9f, 1.6f, Next()), Next() * 360f);
        }
    }

    static void FogBand(Transform parent, string name, Material material, Vector3 position, Vector2 size, float speed, float seed)
    {
        var slot = Group(name, parent, position);
        var model = Group("Model", slot);
        Primitive(PrimitiveType.Quad, "Sheet", model, material, Vector3.zero, Vector3.zero, new Vector3(size.x, size.y, 1f));
        var drift = slot.gameObject.AddComponent<ForestFogDrift>();
        Set(drift, "scrollSpeed", speed);
        Set(drift, "seed", seed);
    }

    static void SetupFireflyParticles(GameObject go, Material material)
    {
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startSpeed = 0f;
        main.startLifetime = 100000f;
        main.maxParticles = 100;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    // ---------- placing models ----------

    // A slot with its "Model" child (the real asset goes there). Returns the Model transform.
    static Transform ModelGroup(string name, Transform parent, Vector3 position = default)
    {
        var slot = Group(name, parent, position);
        return Group("Model", slot);
    }

    // Instance of an imported model, standing on the ground at (x, z), scaled so it is
    // `height` metres tall; `slim` narrows it (conifers read better tall and thin).
    static GameObject Tree(Transform parent, string name, GameObject asset, Vector3 basePosition, float height, float yaw, float slim)
    {
        var go = Instance(asset, parent, name);
        var root = asset.transform;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * root.localRotation;
        var measured = Bounds(go).size.y;
        var k = measured > 0f ? height / measured : 1f;
        go.transform.localScale = Vector3.Scale(root.localScale, new Vector3(k * slim, k, k * slim));
        // Sink the base a little so uneven ground never shows a floating root.
        go.transform.localPosition = new Vector3(basePosition.x, GroundHeight(basePosition.x, basePosition.z) - 0.25f, basePosition.z);
        return go;
    }

    // Small prop: `size` is its largest dimension in metres.
    static GameObject Prop(Transform parent, string name, GameObject asset, float x, float z, float size, float yaw)
    {
        var go = Instance(asset, parent, name);
        var root = asset.transform;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * root.localRotation;
        var b = Bounds(go).size;
        var largest = Mathf.Max(b.x, Mathf.Max(b.y, b.z));
        go.transform.localScale = root.localScale * (largest > 0f ? size / largest : 1f);
        go.transform.localPosition = new Vector3(x, GroundHeight(x, z) - 0.05f, z);
        return go;
    }

    static GameObject Instance(GameObject asset, Transform parent, string name)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        go.name = name;
        go.transform.localPosition = Vector3.zero;
        foreach (var renderer in go.GetComponentsInChildren<Renderer>())
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        return go;
    }

    static Bounds Bounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return default;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    // Swaps the near pine materials of one instance for a layer's versions.
    static void Recolor(GameObject go, Material bark, Material leaves)
    {
        foreach (var renderer in go.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                if (materials[i].name == PineBark) materials[i] = bark;
                else if (materials[i].name == PineLeaves) materials[i] = leaves;
            }
            renderer.sharedMaterials = materials;
        }
    }

    // ---------- ground ----------

    // Gentle forest floor: flat in the clearing, rising into two low knolls at the sides
    // between the mid trees, with a little noise so it never reads as a plane.
    static float GroundHeight(float x, float z)
    {
        var sides = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 50f, Mathf.Abs(x)));
        var band = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 45f, z)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(80f, 112f, z)));
        var knolls = 3.2f * sides * band;
        var noise = (Mathf.PerlinNoise(x * 0.045f + 3.1f, z * 0.045f + 7.7f) - 0.5f) * 1.1f;
        var near = Mathf.InverseLerp(4f, 20f, z); // keep the floor right in front of the camera quiet
        return knolls + noise * Mathf.Lerp(0.3f, 1f, near);
    }

    // Writes (or rewrites in place, keeping its GUID) the floor mesh asset.
    static Mesh GroundMesh(string path)
    {
        const float x0 = -170f, x1 = 170f, z0 = 0f, z1 = 175f, step = 3f;
        var nx = Mathf.RoundToInt((x1 - x0) / step) + 1;
        var nz = Mathf.RoundToInt((z1 - z0) / step) + 1;
        var vertices = new Vector3[nx * nz];
        var uvs = new Vector2[nx * nz];
        for (var iz = 0; iz < nz; iz++)
        for (var ix = 0; ix < nx; ix++)
        {
            var x = x0 + ix * step;
            var z = z0 + iz * step;
            vertices[iz * nx + ix] = new Vector3(x, GroundHeight(x, z), z);
            uvs[iz * nx + ix] = new Vector2(x, z) / 3.5f; // one texture tile per 3.5 m
        }
        var triangles = new int[(nx - 1) * (nz - 1) * 6];
        var t = 0;
        for (var iz = 0; iz < nz - 1; iz++)
        for (var ix = 0; ix < nx - 1; ix++)
        {
            var a = iz * nx + ix;
            triangles[t++] = a; triangles[t++] = a + nx; triangles[t++] = a + 1;
            triangles[t++] = a + 1; triangles[t++] = a + nx; triangles[t++] = a + nx + 1;
        }

        EnsureFolder(Path.GetDirectoryName(path));
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        var isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = "ForestGround";
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        return mesh;
    }

    // ---------- importing ----------

    // Loads Art/Models/<name>.fbx with its materials remapped to our URP materials
    // (source material name in the FBX -> material). Reimports only if something changed.
    static GameObject ModelAsset(string name, params (string source, Material target)[] remaps)
    {
        var path = $"{Models}/{name}.fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
        var changed = false;
        if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            changed = true;
        }
        if (importer.importAnimation || importer.animationType != ModelImporterAnimationType.None)
        {
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            changed = true;
        }
        if (importer.importCameras || importer.importLights)
        {
            importer.importCameras = false;
            importer.importLights = false;
            changed = true;
        }
        var map = importer.GetExternalObjectMap();
        foreach (var (source, target) in remaps)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), source);
            if (map.TryGetValue(id, out var current) && current == target) continue;
            importer.AddRemap(id, target);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static Texture2D ArtTexture(string file, bool normalMap = false, bool cutout = false, TextureWrapMode wrap = TextureWrapMode.Repeat)
    {
        var path = $"{ArtTextures}/{file}";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
        var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.alphaIsTransparency != cutout || importer.mipMapsPreserveCoverage != cutout
            || importer.wrapMode != wrap || importer.maxTextureSize != 1024 || importer.sRGBTexture == normalMap)
        {
            importer.textureType = type;
            importer.sRGBTexture = !normalMap;
            importer.alphaIsTransparency = cutout;
            // Keeps alpha-clipped needles and fronds from thinning out in the smaller mips.
            importer.mipMapsPreserveCoverage = cutout;
            importer.alphaTestReferenceValue = 0.5f;
            importer.wrapMode = wrap;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------- materials ----------

    // URP Lit for the real assets. `cutout` = alpha-clipped and double-sided (needles,
    // fronds, grass cards). Emission without a map is a flat colour: the fog in front.
    static Material Lit(string name, Color color, Texture texture = null, Texture normal = null, bool cutout = false,
        Color emission = default, float emissionStrength = 1f, Texture emissionMap = null, Vector2? tiling = null, float smoothness = 0.05f)
    {
        var glow = emission.maxColorComponent > 0f ? emissionStrength : 0f;
        // _EmissionColor is HDR, so Unity takes it as linear: convert from the sRGB hex.
        var material = LitMaterial($"{Materials}/{name}.mat", color, smoothness, 0f, emission.linear, glow, texture);
        material.SetTexture("_BumpMap", normal);
        material.SetFloat("_BumpScale", 1f);
        material.SetTexture("_EmissionMap", emissionMap);
        material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
        material.SetFloat("_Cutoff", 0.5f);
        material.SetFloat("_Cull", cutout ? 0f : 2f);
        material.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
        BaseShaderGUI.SetMaterialKeywords(material);
        if (normal != null) material.EnableKeyword("_NORMALMAP");
        else material.DisableKeyword("_NORMALMAP");
        EditorUtility.SetDirty(material);
        return material;
    }

    // Pale, very transparent sheet; tiling keeps the fog's wisps the same size on wide bands.
    static Material FogMaterial(string path, Texture texture, float alpha, float tilingX)
    {
        var color = Hex("#cfeee4");
        color.a = alpha;
        var material = TransparentUnlitMaterial(path, color, texture);
        material.SetTextureScale("_BaseMap", new Vector2(tilingX, 1f));
        EditorUtility.SetDirty(material);
        return material;
    }

    // ---------- procedural "paint" ----------

    // The real Moon (NASA LRO colour map, near side, orthographic) inside a wide soft
    // halo. Additive, so the colour carries the brightness and alpha the falloff.
    static Texture2D MoonTexture(int size)
    {
        var map = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        map.LoadImage(File.ReadAllBytes($"{ArtTextures}/lroc_color_poles_1k.jpg"));
        var texture = Procedural(size, size, (u, v) => MoonPixel(u, v, map));
        Object.DestroyImmediate(map);
        return texture;
    }

    static Color MoonPixel(float u, float v, Texture2D map)
    {
        // The disc fills the inner 30% of the quad, as the placeholder did.
        const float discRadius = 0.3f;
        var dx = u - 0.5f;
        var dy = v - 0.5f;
        var r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
        var disc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(discRadius - 0.008f, discRadius + 0.008f, r));
        // The (1 - r^2)^2 factor takes the halo to exactly zero at the quad edge (no visible ring).
        var edge = Mathf.Max(0f, 1f - r * r);
        var halo = (0.38f * Mathf.Exp(-r * r / (2f * 0.24f * 0.24f)) + 0.12f * Mathf.Exp(-r * r / (2f * 0.42f * 0.42f))) * edge * edge;

        var surface = Hex("#eef3dc");
        if (disc > 0f)
        {
            var px = Mathf.Clamp(dx * 2f / discRadius, -1f, 1f);
            var py = Mathf.Clamp(dy * 2f / discRadius, -1f, 1f);
            var pz = Mathf.Sqrt(Mathf.Max(0f, 1f - px * px - py * py));
            var lon = Mathf.Atan2(px, pz);
            var lat = Mathf.Asin(py);
            var sample = map.GetPixelBilinear(0.5f + lon / (2f * Mathf.PI), 0.5f + lat / Mathf.PI);
            // Albedo around 0.35 on average: lift it so the full moon is bright, then a
            // touch of limb darkening.
            var brightness = Mathf.Clamp01(sample.grayscale * 2.1f) * Mathf.Lerp(0.82f, 1f, pz);
            surface = Hex("#eef3dc") * brightness;
        }
        var color = Color.Lerp(Hex("#bfe6d6"), surface, disc);
        color.a = r >= 1f ? 0f : Mathf.Clamp01(Mathf.Max(disc, halo));
        return color;
    }

    // Soft horizontal band of wisps. Only whole-number frequencies along u, so the texture
    // tiles seamlessly while it scrolls sideways.
    static Color FogPixel(float u, float v)
    {
        const float tau = Mathf.PI * 2f;
        var warp = 0.08f * Mathf.Sin(tau * (u * 2f) + 1.1f) + 0.05f * Mathf.Sin(tau * (u * 5f) + 2.7f);
        var w = v + warp;
        var profile = Mathf.SmoothStep(0f, 1f, w / 0.4f) * Mathf.SmoothStep(0f, 1f, (1f - w) / 0.5f);
        var wisps = 0.55f
                    + 0.25f * Mathf.Sin(tau * (u * 3f + 0.12f * Mathf.Sin(tau * u * 2f)) + v * 3f)
                    + 0.15f * Mathf.Sin(tau * u * 7f + 1.3f + v * 5f)
                    + 0.08f * Mathf.Sin(tau * u * 13f + 4.1f - v * 4f);
        var color = Hex("#cfeee4");
        color.a = Mathf.Clamp01(profile * wisps * 1.3f);
        return color;
    }

    // Small warm core (#e9f59a) inside a faint, tight yellow-green glow (#b8d95a): a soft point
    // of light, not a glowing ball.
    static Color FireflyPixel(float u, float v)
    {
        var dx = u - 0.5f;
        var dy = v - 0.5f;
        var r2 = (dx * dx + dy * dy) * 4f;
        var core = Mathf.Exp(-r2 / (2f * 0.08f * 0.08f));
        var glow = 0.32f * Mathf.Exp(-r2 / (2f * 0.22f * 0.22f));
        var color = Color.Lerp(Hex("#b8d95a"), Hex("#e9f59a"), core / Mathf.Max(0.0001f, core + glow));
        color.a = r2 >= 1f ? 0f : Mathf.Clamp01(core + glow);
        return color;
    }
}
