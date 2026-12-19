using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static BackgroundSceneKit;

// Builds Assets/Scenes/FloatingIslands.unity: a sunset sky with three floating islands (the
// big one on the left pours a waterfall into the void), drifting clouds, a flock of birds
// now and then and a faint whale far away. Everything visible is a primitive placeholder
// inside a slot (see Assets/FloatingIslands/README.md); run again to rebuild from scratch.
public static class FloatingIslandsSceneBuilder
{
    const string Root = "Assets/FloatingIslands";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/FloatingIslands.unity";

    // The camera sits at the origin looking straight down +z, so the layout can be written
    // in screen fractions (see ScreenPoint) and the sky dome's horizon lands mid-frame.
    const float FieldOfView = 40f;

    [MenuItem("Tools/Animated Background/Build Floating Islands Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- placeholder textures ----------
        // The frame spans elevations -20..20 degrees, i.e. v 0.39..0.61 on the dome: the
        // design's three colours are packed into that band, horizon peach at the bottom.
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#f8c9a6"), (0.40f, "#f8c9a6"), (0.49f, "#d9c6d8"), (0.60f, "#7db4ec"), (1.00f, "#5f9ade")), mipmaps: false);
        var sunTexture = SaveTexture(Textures + "/PH_SunDisk.png", Procedural(128, 128, SunPixel));
        var dotTexture = SaveTexture(Textures + "/PH_SoftDot.png", SoftDot(64, 0.3f));
        var cloudWideTexture = SaveTexture(Textures + "/PH_CloudWide.png", Procedural(256, 128, (u, v) => CloudPixel(u * 2f, v, 0.2f, WideCloud)));
        var cloudPuffyTexture = SaveTexture(Textures + "/PH_CloudPuffy.png", Procedural(128, 128, (u, v) => CloudPixel(u, v, 0.24f, PuffyCloud)));
        var whaleTexture = SaveTexture(Textures + "/PH_WhaleSilhouette.png", Procedural(256, 128, WhalePixel));
        var streakTexture = SaveTexture(Textures + "/PH_WaterfallStreaks.png", Procedural(64, 256, StreakPixel), wrap: TextureWrapMode.Repeat);

        // ---------- materials ----------
        var mats = new IslandMaterials
        {
            Grass = LitMaterial(Materials + "/PH_Grass.mat", Hex("#74c77f"), 0.05f),
            Rock = LitMaterial(Materials + "/PH_Rock.mat", Hex("#9c7660"), 0.05f),
            Trunk = LitMaterial(Materials + "/PH_TreeTrunk.mat", Hex("#6b4a3a"), 0.05f),
            CanopyDark = LitMaterial(Materials + "/PH_CanopyDark.mat", Hex("#4fa266"), 0.05f),
            CanopyLight = LitMaterial(Materials + "/PH_CanopyLight.mat", Hex("#5cb874"), 0.05f),
        };
        var skyMaterial = UnlitMaterial(Materials + "/PH_SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var sunMaterial = AdditiveMaterial(Materials + "/PH_Sun.mat", sunTexture, Hex("#fff6dc", 1.6f));
        var haloMaterial = AdditiveMaterial(Materials + "/PH_SunHalo.mat", dotTexture, Hex("#ffd9b0", 0.45f));
        var cloudFarMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudFar.mat", Hex("#fff6f4e6"), cloudWideTexture);
        var cloudFarPuffyMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudFarPuffy.mat", Hex("#fff6f4e6"), cloudPuffyTexture);
        var cloudNearMaterial = TransparentUnlitMaterial(Materials + "/PH_CloudNear.mat", Hex("#fffffff5"), cloudWideTexture);
        var whaleMaterial = TransparentUnlitMaterial(Materials + "/PH_Whale.mat", Hex("#3d5a8038"), whaleTexture); // 0x38 = 22 % opacity
        var birdMaterial = UnlitMaterial(Materials + "/PH_Bird.mat", Hex("#4b4760"));
        var mistMaterial = AdditiveMaterial(Materials + "/PH_Mist.mat", dotTexture, Hex("#ffffff", 0.2f));

        var waterfallMaterial = ShaderMaterial(Root + "/Materials/M_Waterfall.mat", "FloatingIslands/Waterfall");
        waterfallMaterial.SetTexture("_BaseMap", streakTexture);
        waterfallMaterial.SetColor("_BaseColor", Hex("#eef9ff"));

        // DefaultPost also turns off the pipeline's tonemapping (it greys out the pastel sky).
        var profile = VolumeProfileAsset(Root + "/Settings/FloatingIslandsVolume.asset", p => DefaultPost(p, 1f, 0.6f, 0.12f));

        // ---------- rendering & light ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = SpoutCamera(rendering, Vector3.zero, Vector3.zero, FieldOfView, Hex("#f8c9a6"));
        var drift = camera.gameObject.AddComponent<CameraDrift>();
        Set(drift, "yawAmplitude", 1f);
        GlobalVolume(rendering, profile);
        // Warm low sun from the right and slightly behind the camera, so the islands show
        // a lit right side and a shaded left/under side, as in the sketch.
        DirectionalLight(rendering, "Sunlight", Hex("#ffe4c8"), 0.6f, new Vector3(42f, -50f, 0f));
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#c8c8e0");
        RenderSettings.ambientEquatorColor = Hex("#d4bcb4");
        RenderSettings.ambientGroundColor = Hex("#b4a0aa");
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

        BuildWhale(sky, whaleMaterial);
        BuildBirds(sky, birdMaterial);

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
        var islands = Group("Islands");
        var big = Island(islands, "Island_Big", mats, ScreenPoint(0.22f, 0.43f, 70f), 11f, -16f,
            new[] { (0.25f, 0.30f, 1.0f), (-0.10f, 0.45f, 1.25f), (0.55f, -0.05f, 0.85f), (-0.55f, 0.15f, 0.9f), (0.10f, -0.40f, 0.75f) },
            amplitude: 0.6f, period: 11f, phase: 0f);
        BuildWaterfall(big.slot, big.size, big.tilt, waterfallMaterial, mistMaterial);

        Island(islands, "Island_Right", mats, ScreenPoint(0.84f, 0.36f, 90f), 10.5f, -18f,
            new[] { (-0.20f, 0.30f, 1.1f), (0.35f, 0.10f, 0.9f), (0.0f, -0.35f, 0.7f) },
            amplitude: 0.7f, period: 13f, phase: 2.1f);

        Island(islands, "Island_Top", mats, ScreenPoint(0.50f, 0.15f, 120f), 7.5f, -24f,
            new[] { (0.15f, 0.2f, 1.1f), (-0.35f, -0.1f, 0.8f) },
            amplitude: 0.8f, period: 9f, phase: 4.2f);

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

    // ---------- islands ----------

    class IslandMaterials
    {
        public Material Grass, Rock, Trunk, CanopyDark, CanopyLight;
    }

    // Rock underside: squashed spheres, each narrower and lower than the last, stacked
    // into a lumpy taper that ends in a point. (radius, centre y, height, x/z offsets),
    // in units of the island radius.
    static readonly (float r, float y, float h, float dx, float dz)[] RockLobes =
    {
        (1.00f, -0.28f, 0.60f, 0.00f, 0.00f),
        (0.80f, -0.55f, 0.70f, 0.06f, -0.04f),
        (0.60f, -0.85f, 0.70f, -0.05f, 0.05f),
        (0.40f, -1.12f, 0.60f, 0.05f, -0.03f),
        (0.24f, -1.34f, 0.50f, -0.02f, 0.02f),
        (0.10f, -1.52f, 0.40f, 0.02f, 0.00f),
    };

    // Boulders bulging out of the taper on the camera side, so it reads as rock and not
    // as a stack of plates. (x, y, z, radius) in units of the island radius.
    static readonly Vector4[] RockBumps =
    {
        new(0.55f, -0.50f, -0.50f, 0.32f), new(-0.40f, -0.75f, -0.40f, 0.28f),
        new(0.30f, -0.95f, -0.32f, 0.26f), new(-0.20f, -1.15f, -0.22f, 0.18f),
    };

    // The slot (origin at grass level) carries IslandBob; the placeholder is scaled to the
    // island radius and tipped towards the camera so the grass top reads from eye level.
    // Trees are their own slot so the tree models can be swapped separately.
    static (Transform slot, float size, float tilt) Island(Transform parent, string name, IslandMaterials m,
        Vector3 position, float size, float tilt, (float x, float z, float s)[] trees,
        float amplitude, float period, float phase)
    {
        var slot = Slot(name, parent, out var placeholder, position);
        placeholder.localScale = Vector3.one * size;
        placeholder.localEulerAngles = new Vector3(tilt, 0f, 0f);

        Primitive(PrimitiveType.Cylinder, "GrassTop", placeholder, m.Grass, new Vector3(0f, 0.02f, 0f), Vector3.zero, new Vector3(2.1f, 0.06f, 2.1f));
        for (var i = 0; i < RockLobes.Length; i++)
        {
            var lobe = RockLobes[i];
            Primitive(PrimitiveType.Sphere, $"Rock_{i}", placeholder, m.Rock, new Vector3(lobe.dx, lobe.y, lobe.dz),
                new Vector3(0f, i * 37f, 0f), new Vector3(lobe.r * 2f, lobe.h, lobe.r * 2f));
        }
        for (var i = 0; i < RockBumps.Length; i++)
        {
            var b = RockBumps[i];
            Primitive(PrimitiveType.Sphere, $"Boulder_{i}", placeholder, m.Rock, new Vector3(b.x, b.y, b.z),
                new Vector3(0f, i * 53f, 0f), new Vector3(b.w * 2f, b.w * 1.5f, b.w * 2f));
        }

        Slot("Trees", slot, out var treesPlaceholder);
        treesPlaceholder.localScale = Vector3.one * size;
        treesPlaceholder.localEulerAngles = new Vector3(tilt, 0f, 0f);
        for (var i = 0; i < trees.Length; i++)
            Tree(treesPlaceholder, $"Tree_{i}", m, trees[i].x, trees[i].z, trees[i].s, i % 2 == 0);

        var bob = slot.gameObject.AddComponent<IslandBob>();
        Set(bob, "amplitude", amplitude);
        Set(bob, "period", period);
        Set(bob, "phase", phase);
        return (slot, size, tilt);
    }

    // A round-canopy tree; `s` = 1 is about 0.4 island radii tall.
    static void Tree(Transform parent, string name, IslandMaterials m, float x, float z, float s, bool darkCanopy)
    {
        var tree = Group(name, parent, new Vector3(x, 0.08f, z));
        tree.localScale = Vector3.one * (s * 0.75f);
        Primitive(PrimitiveType.Cylinder, "Trunk", tree, m.Trunk, new Vector3(0f, 0.1f, 0f), Vector3.zero, new Vector3(0.05f, 0.1f, 0.05f));
        Primitive(PrimitiveType.Sphere, "Canopy", tree, darkCanopy ? m.CanopyDark : m.CanopyLight,
            new Vector3(0f, 0.3f, 0f), Vector3.zero, new Vector3(0.26f, 0.3f, 0.26f));
        Primitive(PrimitiveType.Sphere, "CanopyTop", tree, darkCanopy ? m.CanopyLight : m.CanopyDark,
            new Vector3(0.04f, 0.42f, -0.02f), Vector3.zero, new Vector3(0.16f, 0.18f, 0.16f));
    }

    // Hangs off the outer-left rim of the big island, where the rock below has already
    // tapered away, so it pours straight into the void. It is inside the island slot so it
    // bobs with it. The quad's top edge is the lip; the shader fades its bottom into the mist.
    static void BuildWaterfall(Transform island, float size, float tilt, Material material, Material mistMaterial)
    {
        const float length = 22f;
        const float width = 5f;
        var lip = Quaternion.Euler(tilt, 0f, 0f) * new Vector3(-0.86f, 0.07f, -0.52f) * size;
        var slot = Slot("Waterfall", island, out var placeholder, lip + new Vector3(0f, 0f, -0.4f));
        Primitive(PrimitiveType.Quad, "Fall", placeholder, material, new Vector3(0f, -length * 0.5f, 0f), Vector3.zero, new Vector3(width, length, 1f));

        var mist = new GameObject("Mist");
        mist.transform.SetParent(slot, false);
        mist.transform.localPosition = new Vector3(0f, -length * 0.72f, -0.5f);
        SetupMist(mist, mistMaterial);
    }

    static void SetupMist(GameObject go, Material material)
    {
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = 7f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(4f, 7f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emission = system.emission;
        emission.rateOverTime = 5f;
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(5f, 1f, 1.5f);
        shape.rotation = new Vector3(-90f, 0f, 0f); // emit upwards
        shape.randomDirectionAmount = 0.6f;

        var color = system.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.3f), new GradientAlphaKey(0f, 1f) });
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
    // island; the script fades it in and out at the ends.
    static void BuildWhale(Transform parent, Material material)
    {
        const float distance = 400f;
        const float duration = 160f;
        var width = 0.15f * 2f * HalfWidth(distance);
        var slot = Slot("Whale", parent, out var placeholder, ScreenPoint(-0.04f, 0.2f, distance));
        var body = Primitive(PrimitiveType.Quad, "Silhouette", placeholder, material, Vector3.zero, Vector3.zero, new Vector3(width, width * 0.5f, 1f));

        var glide = slot.gameObject.AddComponent<IslandsWhaleGlide>();
        var so = new SerializedObject(glide);
        var list = so.FindProperty("renderers");
        list.arraySize = 1;
        list.GetArrayElementAtIndex(0).objectReferenceValue = body.GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(glide, "travel", 0.42f * 2f * HalfWidth(distance));
        Set(glide, "duration", duration);
        Set(glide, "undulation", 3f);
        Set(glide, "startTimeOffset", duration * 0.4f);
    }

    // Four small V-shaped birds in a loose line. Each wing is a pivot at the body with a
    // flat cube hanging off it, so IslandsBirdFlight can flap it by rotating the pivot.
    static void BuildBirds(Transform parent, Material material)
    {
        const float distance = 80f;
        var halfSpan = HalfWidth(distance) + 10f;
        var slot = Slot("Birds", parent, out var placeholder, new Vector3(halfSpan * 2f, 0f, distance));
        var offsets = new[] { new Vector3(0f, 0f, 0f), new Vector3(-2.6f, -0.9f, 1f), new Vector3(-4.8f, 0.5f, -1f), new Vector3(-7f, -1.3f, 0.5f) };
        var sizes = new[] { 1f, 0.85f, 0.9f, 0.75f };

        var wings = new Transform[offsets.Length * 2];
        for (var i = 0; i < offsets.Length; i++)
        {
            var bird = Group($"Bird_{i}", placeholder, offsets[i]);
            bird.localScale = Vector3.one * sizes[i];
            Primitive(PrimitiveType.Sphere, "Body", bird, material, Vector3.zero, Vector3.zero, new Vector3(0.4f, 0.22f, 0.22f));
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? -1f : 1f;
                var pivot = Group(side == 0 ? "Wing_L" : "Wing_R", bird);
                Primitive(PrimitiveType.Cube, "Wing", pivot, material, new Vector3(sign * 0.55f, 0f, 0f), Vector3.zero, new Vector3(1.1f, 0.1f, 0.3f));
                wings[i * 2 + side] = pivot;
            }
        }

        var flight = slot.gameObject.AddComponent<IslandsBirdFlight>();
        var so = new SerializedObject(flight);
        var list = so.FindProperty("wings");
        list.arraySize = wings.Length;
        for (var i = 0; i < wings.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = wings[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(flight, "halfSpan", halfSpan);
        // Between screen heights 0.12 and 0.28: well above the person's head.
        Set(flight, "heightRange", new Vector2(ScreenPoint(0f, 0.28f, distance).y, ScreenPoint(0f, 0.12f, distance).y));
    }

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

    // Side-view whale facing +x (right): tapered body, small pectoral fin, crescent flukes.
    // Supersampled so the silhouette edge comes out antialiased.
    static Color WhalePixel(float u, float v)
    {
        const int n = 3;
        var coverage = 0f;
        for (var i = 0; i < n; i++)
        for (var j = 0; j < n; j++)
            if (InsideWhale(u + (i - 1) / (256f * n), v + (j - 1) / (128f * n))) coverage += 1f;
        return new Color(1f, 1f, 1f, coverage / (n * n));
    }

    static bool InsideWhale(float u, float v)
    {
        // Body from the tail stock (u 0.24) to the nose (u 0.94).
        var s = (u - 0.24f) / 0.70f;
        if (s >= 0f && s <= 1f)
        {
            var half = 0.04f + 0.22f * Mathf.Pow(Mathf.Sin(Mathf.Min(s * 1.35f, 1f) * Mathf.PI * 0.5f), 1.2f) * Mathf.Sqrt(1f - Mathf.Pow(s, 3f));
            var centre = 0.52f - 0.04f * s;
            var top = centre + half * 0.85f;
            var bottom = centre - half * 1.1f;
            if (v < top && v > bottom) return true;
        }
        // Pectoral fin, a slanted ellipse under the front of the body.
        {
            var fx = u - 0.66f;
            var fy = v - 0.25f;
            var rx = fx * 0.8f + fy * 0.6f;
            var ry = -fx * 0.6f + fy * 0.8f;
            if (rx * rx / (0.09f * 0.09f) + ry * ry / (0.035f * 0.035f) < 1f) return true;
        }
        // Flukes: a crescent spreading up and down from the tail stock, notched in the middle.
        if (u > 0.04f && u < 0.26f)
        {
            var k = (0.26f - u) / 0.22f;
            var dy = Mathf.Abs(v - 0.52f);
            var spread = 0.035f + 0.26f * Mathf.Pow(k, 0.7f);
            var inner = k > 0.75f ? (k - 0.75f) * 0.5f : 0f; // trailing edge notch
            var swept = 0.24f * k * k;                       // tips sweep back
            if (dy < spread && dy > inner && dy > swept - 0.02f && (dy < 0.06f || k > 0.25f + dy * 1.2f)) return true;
        }
        return false;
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
