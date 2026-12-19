using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/AuroraLake.unity: night sky, aurora curtains, two mountain ranges
// and a still lake that mirrors them. Everything visible is a primitive placeholder
// inside a slot (see Assets/AuroraLake/README.md); run again to rebuild from scratch.
public static class AuroraLakeSceneBuilder
{
    const string Root = "Assets/AuroraLake";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/AuroraLake.unity";

    // Camera stands 1.6 m above the lake and looks up 6 degrees, which puts the horizon
    // a bit below the middle of the frame, as in the sketch.
    static readonly Vector3 CameraPosition = new(0f, 1.6f, 0f);

    [MenuItem("Tools/Animated Background/Build Aurora Lake Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- placeholder textures and materials ----------
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#02050c"), (0.48f, "#0a1a2c"), (0.50f, "#163a5c"), (0.54f, "#0e2440"),
            (0.62f, "#081528"), (0.78f, "#040814"), (1.00f, "#020409")), mipmaps: false);
        var auroraTexture = SaveTexture(Textures + "/PH_AuroraPanel.png", Procedural(64, 256, AuroraPixel));
        var starTexture = SaveTexture(Textures + "/PH_StarDot.png", SoftDot());

        var skyMaterial = UnlitMaterial(Materials + "/PH_SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var backMaterial = UnlitMaterial(Materials + "/PH_MountainsBack.mat", Hex("#0c1a2e"));
        var frontMaterial = UnlitMaterial(Materials + "/PH_MountainsFront.mat", Hex("#060d1a"));
        var auroraMaterial = AdditiveMaterial(Materials + "/PH_AuroraCurtain.mat", auroraTexture, Color.white);
        var starMaterial = AdditiveMaterial(Materials + "/PH_Star.mat", starTexture, Color.white);
        var shootingMaterial = AdditiveMaterial(Materials + "/PH_ShootingStar.mat", starTexture, Hex("#ffffff", 2f));

        var waterMaterial = ShaderMaterial(Root + "/Materials/M_LakeWater.mat", "AnimatedBackground/PlanarReflectionWater");
        waterMaterial.SetColor("_BaseColor", Hex("#03070f"));
        waterMaterial.SetColor("_ReflectionTint", Hex("#b8d0ff"));
        waterMaterial.SetFloat("_ReflectionStrength", 0.55f);

        var profile = VolumeProfileAsset(Root + "/Settings/AuroraLakeVolume.asset", p => DefaultPost(p, 0.8f, 1.2f, 0.25f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = SpoutCamera(rendering, CameraPosition, new Vector3(-6f, 0f, 0f), 40f, Hex("#040814"));
        camera.gameObject.AddComponent<CameraDrift>();
        GlobalVolume(rendering, profile);
        // Placeholders are unlit; the moonlight is here for the real (lit) mountain meshes.
        DirectionalLight(rendering, "Moonlight", Hex("#9fb4ff"), 0.15f, new Vector3(20f, -30f, 0f));

        // ---------- sky ----------
        var sky = Group("Sky");
        var dome = Slot("SkyDome", sky, out var domePlaceholder, CameraPosition);
        Primitive(PrimitiveType.Sphere, "Dome", domePlaceholder, skyMaterial, Vector3.zero, Vector3.zero, Vector3.one * 2000f);

        var stars = new GameObject("StarField");
        stars.transform.SetParent(sky, false);
        stars.transform.localPosition = CameraPosition;
        SetupStarParticles(stars, starMaterial);
        stars.AddComponent<StarField>();

        BuildShootingStar(sky, shootingMaterial);

        // ---------- aurora ----------
        var aurora = Group("Aurora");
        Curtain(aurora, "Ribbon_Main", auroraMaterial, new Vector3(0f, 0f, 520f), panels: 56,
            width: 1000f, baseHeight: 70f, height: 120f, depth: 70f, cycles: 1.3f, tint: new Color(0.85f, 1.15f, 0.95f), seed: 0f);
        Curtain(aurora, "Ribbon_High", auroraMaterial, new Vector3(-60f, 0f, 660f), panels: 48,
            width: 1000f, baseHeight: 165f, height: 95f, depth: 80f, cycles: 1f, tint: new Color(0.75f, 0.55f, 1.25f), seed: 11f);
        Curtain(aurora, "Ribbon_Low", auroraMaterial, new Vector3(240f, 0f, 450f), panels: 32,
            width: 480f, baseHeight: 58f, height: 75f, depth: 40f, cycles: 1.6f, tint: new Color(0.45f, 0.85f, 0.65f), seed: 23f);

        // ---------- landscape ----------
        var landscape = Group("Landscape");
        // (x, peak height, half width) of each peak; the middle stays low, behind the person.
        Mountains(landscape, "Mountains_Back", backMaterial, 260f, 30f, new[]
        {
            new Vector3(-330f, 44f, 80f), new Vector3(-250f, 40f, 70f), new Vector3(-170f, 52f, 60f),
            new Vector3(-90f, 34f, 55f), new Vector3(-20f, 24f, 60f), new Vector3(60f, 30f, 50f),
            new Vector3(130f, 55f, 65f), new Vector3(210f, 38f, 55f), new Vector3(290f, 48f, 70f),
            new Vector3(360f, 36f, 70f),
        });
        Mountains(landscape, "Mountains_Front", frontMaterial, 170f, 20f, new[]
        {
            new Vector3(-260f, 22f, 60f), new Vector3(-200f, 18f, 60f), new Vector3(-120f, 26f, 50f),
            new Vector3(-40f, 12f, 50f), new Vector3(50f, 14f, 55f), new Vector3(120f, 24f, 45f),
            new Vector3(190f, 20f, 60f), new Vector3(260f, 16f, 55f),
        });

        var lake = Slot("Lake", landscape, out var lakePlaceholder);
        var water = Primitive(PrimitiveType.Plane, "Water", lakePlaceholder, waterMaterial,
            new Vector3(0f, 0f, 190f), Vector3.zero, new Vector3(100f, 1f, 40f));
        water.layer = 4; // Water: left out of the reflection
        var reflection = water.AddComponent<PlanarReflection>();
        Set(reflection, "sourceCamera", camera);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // Green near the bottom fading up through teal to violet, soft at the sides and at the
    // lower edge (a hard lower edge turns the row of panels into a flat stripe).
    static Color AuroraPixel(float u, float v)
    {
        var color = Sample(new[] { (0f, "#6dffc4"), (0.35f, "#3dffa8"), (0.6f, "#2fd6c8"), (0.85f, "#8a6dff"), (1f, "#b27dff") }, v);
        var vertical = Mathf.SmoothStep(0f, 1f, v / 0.22f) * Mathf.Pow(1f - v, 1.4f);
        var horizontal = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.9f);
        color.a = vertical * horizontal;
        return color;
    }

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

    static void Curtain(Transform parent, string name, Material material, Vector3 position, int panels, float width,
        float baseHeight, float height, float depth, float cycles, Color tint, float seed)
    {
        var slot = Slot(name, parent, out var placeholder, position);
        for (var i = 0; i < panels; i++)
            Primitive(PrimitiveType.Quad, $"Panel_{i:00}", placeholder, material, Vector3.zero, Vector3.zero, Vector3.one);

        var curtain = slot.gameObject.AddComponent<AuroraCurtain>();
        Set(curtain, "panelRoot", placeholder);
        Set(curtain, "width", width);
        Set(curtain, "baseHeight", baseHeight);
        Set(curtain, "height", height);
        Set(curtain, "depthAmplitude", depth);
        Set(curtain, "waveCycles", cycles);
        Set(curtain, "tint", tint);
        Set(curtain, "seed", seed);
        curtain.Pose(0f);
    }

    // Each peak is a cube turned 45 degrees inside a parent scaled to (half width, height):
    // the parent's non-uniform scale shears it into a rhombus whose top half is the peak.
    // The bottom half sits under the lake.
    static void Mountains(Transform parent, string name, Material material, float distance, float depthScale, Vector3[] peaks)
    {
        Slot(name, parent, out var placeholder);
        for (var i = 0; i < peaks.Length; i++)
        {
            var peak = Group($"Peak_{i:00}", placeholder, new Vector3(peaks[i].x, 0f, distance + (i % 3) * 12f));
            peak.localScale = new Vector3(peaks[i].z, peaks[i].y, depthScale);
            Primitive(PrimitiveType.Cube, "Rock", peak, material, Vector3.zero, new Vector3(0f, 0f, 45f), new Vector3(1.4142f, 1.4142f, 1f));
        }
    }
}
