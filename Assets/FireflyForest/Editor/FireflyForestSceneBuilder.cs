using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/FireflyForest.unity: a forest clearing at night under the moon.
// Depth comes from flat tree layers (far, mid, near) that slide against each other as the
// camera sways, fog bands drifting between them and fireflies in the clearing. Everything
// visible is a placeholder inside a slot (see Assets/FireflyForest/README.md); run again
// to rebuild from scratch.
public static class FireflyForestSceneBuilder
{
    const string Root = "Assets/FireflyForest";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/FireflyForest.unity";

    // Eye height 1.6 m, looking up 6 degrees: the ground line ends up around 2/3 down the
    // frame, near the person's head, and the sky and moon get the upper half.
    static readonly Vector3 CameraPosition = new(0f, 1.6f, 0f);

    [MenuItem("Tools/Animated Background/Build Firefly Forest Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- placeholder textures and materials ----------
        // Sphere UVs: v = 0.5 is the horizon, so the stops cover roughly 0 to 30 degrees up.
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 1024,
            (0.00f, "#14403f"), (0.50f, "#14403f"), (0.53f, "#123a3c"), (0.58f, "#0f2c34"),
            (0.64f, "#0b1d29"), (0.70f, "#0a1824"), (1.00f, "#0a1824")), mipmaps: false);
        var moonTexture = SaveTexture(Textures + "/PH_Moon.png", Procedural(256, 256, MoonPixel));
        var coniferTexture = SaveTexture(Textures + "/PH_ConiferSilhouette.png", Procedural(128, 256, ConiferPixel));
        var fogTexture = SaveTexture(Textures + "/PH_FogBand.png", Procedural(512, 128, FogPixel), wrap: TextureWrapMode.Repeat);
        var fireflyTexture = SaveTexture(Textures + "/PH_FireflyGlow.png", Procedural(64, 64, FireflyPixel));

        var skyMaterial = UnlitMaterial(Materials + "/PH_SkyDome.mat", Color.white, skyTexture, bothFaces: true);
        var moonMaterial = AdditiveMaterial(Materials + "/PH_Moon.mat", moonTexture, Color.white);
        var farMaterial = CutoutMaterial(Materials + "/PH_TreesFar.mat", Hex("#1a4a4b"), coniferTexture);
        var midMaterial = CutoutMaterial(Materials + "/PH_TreesMid.mat", Hex("#0f3134"), coniferTexture);
        var nearSilhouetteMaterial = CutoutMaterial(Materials + "/PH_TreesNearSilhouette.mat", Hex("#061316"), coniferTexture);
        var farGroundMaterial = UnlitMaterial(Materials + "/PH_TreelineBase.mat", Hex("#173f41"));
        // Near trunks are Lit so the moonlight already rims them like the real bark will be.
        var trunkMaterial = LitMaterial(Materials + "/PH_NearTrunk.mat", Hex("#0a1e21"), smoothness: 0.05f);
        var groundMaterial = UnlitMaterial(Materials + "/PH_Ground.mat", Hex("#081c1e"));
        var knollMaterial = UnlitMaterial(Materials + "/PH_GroundKnoll.mat", Hex("#0a2224"));
        var fogFar = FogMaterial(Materials + "/PH_FogFar.mat", fogTexture, 0.16f, 3f);
        var fogMid = FogMaterial(Materials + "/PH_FogMid.mat", fogTexture, 0.07f, 1.5f);
        var fogNear = FogMaterial(Materials + "/PH_FogNear.mat", fogTexture, 0.06f, 1f);
        var fireflyMaterial = AdditiveMaterial(Materials + "/PH_Firefly.mat", fireflyTexture, Hex("#ffffff", 3f));

        var profile = VolumeProfileAsset(Root + "/Settings/FireflyForestVolume.asset", p => DefaultPost(p, 0.85f, 1.4f, 0.3f));

        // Flat, dark teal ambient: Lit surfaces stay in the palette instead of picking up
        // the default grey skybox ambient.
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Hex("#0c2226");
        RenderSettings.skybox = null;

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var rig = Group("Camera Rig", rendering, CameraPosition);
        rig.gameObject.AddComponent<ForestCameraSway>();
        var camera = SpoutCamera(rig, Vector3.zero, new Vector3(-6f, 0f, 0f), 40f, Hex("#0a1824"));
        var drift = camera.gameObject.AddComponent<CameraDrift>();
        Set(drift, "yawAmplitude", 0.8f);
        Set(drift, "pitchAmplitude", 0.3f);
        GlobalVolume(rendering, profile);
        // Comes from the moon (upper right, behind the trees): rims the near trunks now and
        // lights the real tree meshes later.
        DirectionalLight(rendering, "Moonlight", Hex("#bfe3d6"), 0.6f, new Vector3(18f, -140f, 0f));

        // ---------- sky ----------
        var sky = Group("Sky");
        Slot("SkyDome", sky, out var domePlaceholder, CameraPosition);
        Primitive(PrimitiveType.Sphere, "Dome", domePlaceholder, skyMaterial, Vector3.zero, Vector3.zero, Vector3.one * 2000f);

        // Upper right of the frame, well away from the person's head.
        // The quad faces the camera; the disc fills the inner 30% of it, the rest is halo.
        Slot("Moon", sky, out var moonPlaceholder, new Vector3(113f, 127f, 362f));
        Primitive(PrimitiveType.Quad, "Disc", moonPlaceholder, moonMaterial, Vector3.zero, new Vector3(-18.3f, 17.3f, 0f), Vector3.one * 72f);

        // ---------- forest layers (back to front) ----------
        var forest = Group("Forest");
        FarTrees(forest, farMaterial, farGroundMaterial);
        MidTrees(forest, midMaterial);
        NearTrees(forest, trunkMaterial, nearSilhouetteMaterial);

        // ---------- ground ----------
        var ground = Slot("Ground", forest, out var groundPlaceholder);
        Primitive(PrimitiveType.Plane, "Floor", groundPlaceholder, groundMaterial,
            new Vector3(0f, 0f, 110f), Vector3.zero, new Vector3(50f, 1f, 25f));
        // Two low mounds, higher at the sides: the ground line curves down into the clearing.
        // They sit between the mid fog (z 30) and the far fog (z 95) so no fog sheet cuts them.
        Primitive(PrimitiveType.Sphere, "Knoll_Left", groundPlaceholder, knollMaterial,
            new Vector3(-42f, -6f, 62f), Vector3.zero, new Vector3(84f, 19f, 42f));
        Primitive(PrimitiveType.Sphere, "Knoll_Right", groundPlaceholder, knollMaterial,
            new Vector3(44f, -6f, 60f), Vector3.zero, new Vector3(80f, 18f, 40f));
        ground.SetSiblingIndex(0);

        // ---------- fog (between the layers) ----------
        var fog = Group("Fog");
        // Each sheet's transparent bottom edge rests on the floor, so the floor never cuts
        // a visible line through it.
        FogBand(fog, "FogBand_Far", fogFar, new Vector3(0f, 7f, 95f), new Vector2(420f, 14f), 0.0035f, 3f);
        FogBand(fog, "FogBand_Mid", fogMid, new Vector3(0f, 3.5f, 30f), new Vector2(170f, 7f), -0.005f, 11f);
        FogBand(fog, "FogBand_Near", fogNear, new Vector3(0f, 1.5f, 14f), new Vector2(70f, 3f), 0.007f, 19f);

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

    // Dense row of small conifers on the horizon, a bit lower behind the person so the
    // clearing reads as open. A long low block fills the gaps between their bases.
    static void FarTrees(Transform parent, Material material, Material baseMaterial)
    {
        Slot("Trees_Far", parent, out var placeholder);
        var random = new System.Random(4);
        float Next() => (float)random.NextDouble();
        var x = -135f;
        var i = 0;
        while (x < 135f)
        {
            var clearing = Mathf.SmoothStep(0.7f, 1f, Mathf.Abs(x) / 55f);
            var height = Mathf.Lerp(11f, 22f, Next()) * clearing;
            var width = height * Mathf.Lerp(0.36f, 0.48f, Next());
            var z = 118f + Next() * 18f;
            Tree(placeholder, $"Tree_{i++:00}", material, new Vector3(x, 0f, z), width, height, Next() < 0.5f);
            x += Mathf.Lerp(3.5f, 7f, Next());
        }
        Primitive(PrimitiveType.Cube, "TreelineBase", placeholder, baseMaterial,
            new Vector3(0f, 0f, 128f), Vector3.zero, new Vector3(300f, 1.6f, 4f));
    }

    // Fewer, taller trees on both sides; the middle stays open so the far layer and fog
    // show through the clearing behind the person.
    static void MidTrees(Transform parent, Material material)
    {
        Slot("Trees_Mid", parent, out var placeholder);
        var trees = new[]
        {
            // x, z, height, width factor
            new Vector4(-38f, 52f, 23f, 0.42f), new Vector4(-29f, 46f, 19f, 0.40f),
            new Vector4(-20.5f, 54f, 21f, 0.36f), new Vector4(-12.5f, 60f, 15f, 0.40f),
            new Vector4(13f, 58f, 16f, 0.38f), new Vector4(21f, 47f, 20f, 0.40f),
            new Vector4(30f, 55f, 24f, 0.38f), new Vector4(40f, 49f, 21f, 0.42f),
        };
        for (var i = 0; i < trees.Length; i++)
        {
            var t = trees[i];
            Tree(placeholder, $"Tree_{i:00}", material, new Vector3(t.x, -0.5f, t.y), t.z * t.w, t.z, i % 2 == 0);
        }
    }

    // Dark trunks at the frame edges with a couple of branches reaching in, plus two young
    // firs between them and the mid layer. Real asset: bark meshes with needle cards.
    static void NearTrees(Transform parent, Material trunk, Material silhouette)
    {
        Slot("Trees_Near", parent, out var placeholder);

        // Boughs are the conifer card turned on its side: its tiers read as drooping needles.
        var left = Group("Trunk_Left", placeholder, new Vector3(-4.3f, 0f, 7.5f));
        Primitive(PrimitiveType.Cylinder, "Trunk", left, trunk, new Vector3(0f, 4f, 0f), new Vector3(0f, 0f, -2f), new Vector3(0.85f, 5f, 0.85f));
        Primitive(PrimitiveType.Cylinder, "Branch_Upper", left, trunk, new Vector3(0.95f, 5.1f, 0f), new Vector3(0f, 0f, -66f), new Vector3(0.12f, 1.1f, 0.12f));
        Primitive(PrimitiveType.Cylinder, "Branch_Lower", left, trunk, new Vector3(0.7f, 4.2f, -0.1f), new Vector3(0f, 0f, -80f), new Vector3(0.08f, 0.7f, 0.08f));
        Primitive(PrimitiveType.Quad, "Bough_Upper", left, silhouette, new Vector3(2.4f, 5.45f, -0.05f), new Vector3(0f, 0f, -96f), new Vector3(1.2f, 3f, 1f));
        Primitive(PrimitiveType.Quad, "Bough_Lower", left, silhouette, new Vector3(1.6f, 4.2f, -0.15f), new Vector3(0f, 0f, -100f), new Vector3(0.7f, 1.7f, 1f));

        var leftBack = Group("Trunk_LeftBack", placeholder, new Vector3(-8.2f, 0f, 16f));
        Primitive(PrimitiveType.Cylinder, "Trunk", leftBack, trunk, new Vector3(0f, 5f, 0f), new Vector3(0f, 0f, 1.5f), new Vector3(0.55f, 6f, 0.55f));

        var right = Group("Trunk_Right", placeholder, new Vector3(5f, 0f, 8f));
        Primitive(PrimitiveType.Cylinder, "Trunk", right, trunk, new Vector3(0f, 4f, 0f), new Vector3(0f, 0f, 1.5f), new Vector3(1f, 5f, 1f));
        Primitive(PrimitiveType.Cylinder, "Branch", right, trunk, new Vector3(-1f, 4.9f, 0f), new Vector3(0f, 0f, 64f), new Vector3(0.12f, 1.1f, 0.12f));
        Primitive(PrimitiveType.Quad, "Bough", right, silhouette, new Vector3(-2.25f, 5.2f, -0.05f), new Vector3(0f, 0f, 94f), new Vector3(0.95f, 2.3f, 1f));

        Tree(placeholder, "Fir_Left", silhouette, new Vector3(-10.5f, -0.3f, 19f), 3.4f, 8f, false);
        Tree(placeholder, "Fir_Right", silhouette, new Vector3(11.5f, -0.3f, 21f), 3.8f, 9.5f, true);
    }

    static void FogBand(Transform parent, string name, Material material, Vector3 position, Vector2 size, float speed, float seed)
    {
        var slot = Slot(name, parent, out var placeholder, position);
        Primitive(PrimitiveType.Quad, "Sheet", placeholder, material, Vector3.zero, Vector3.zero, new Vector3(size.x, size.y, 1f));
        var drift = slot.gameObject.AddComponent<ForestFogDrift>();
        Set(drift, "scrollSpeed", speed);
        Set(drift, "seed", seed);
    }

    // One conifer billboard standing on `basePosition`. Flipped trees break up the repetition.
    static void Tree(Transform parent, string name, Material material, Vector3 basePosition, float width, float height, bool flip)
    {
        Primitive(PrimitiveType.Quad, name, parent, material,
            basePosition + new Vector3(0f, height * 0.5f, 0f), Vector3.zero, new Vector3(flip ? -width : width, height, 1f));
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

    // ---------- materials ----------

    // URP Unlit with alpha clipping: tree silhouettes stay opaque (correct depth against
    // fog and fireflies, no sorting issues) while the texture cuts out their outline.
    static Material CutoutMaterial(string path, Color color, Texture texture)
    {
        var material = UnlitMaterial(path, color, texture, bothFaces: true);
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        BaseShaderGUI.SetMaterialKeywords(material);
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

    // Conifer: thin trunk, then six tiers that are wide at their bottom and narrow at
    // their top, on an overall taper to a point. White; the material tints it per layer.
    static Color ConiferPixel(float u, float v)
    {
        const float trunkTop = 0.08f;
        var x = Mathf.Abs(u - 0.5f);
        var trunk = v < trunkTop + 0.03f ? 0.03f - x : -1f;
        var h = Mathf.InverseLerp(trunkTop, 1f, v);
        var tier = Mathf.Repeat(Mathf.Pow(h, 0.85f) * 6f, 1f);
        var width = 0.48f * (1f - h) * (1f - 0.4f * tier) + 0.008f * Mathf.Sin(v * 140f + u * 9f);
        var canopy = v >= trunkTop ? width - x : -1f;
        var inside = Mathf.Max(trunk, canopy);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(inside / 0.008f + 0.5f));
    }

    // Disc with a couple of faint darker patches and a wide soft halo. Additive, so the
    // colour carries the brightness and alpha the falloff.
    static Color MoonPixel(float u, float v)
    {
        var dx = u - 0.5f;
        var dy = v - 0.5f;
        var r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
        var disc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.29f, 0.31f, r));
        // The (1 - r^2)^2 factor takes the halo to exactly zero at the quad edge (no visible ring).
        var edge = Mathf.Max(0f, 1f - r * r);
        var halo = (0.38f * Mathf.Exp(-r * r / (2f * 0.24f * 0.24f)) + 0.12f * Mathf.Exp(-r * r / (2f * 0.42f * 0.42f))) * edge * edge;
        var mare = 1f - 0.09f * Blob(u, v, 0.45f, 0.56f, 0.07f) - 0.07f * Blob(u, v, 0.56f, 0.45f, 0.05f) - 0.05f * Blob(u, v, 0.52f, 0.6f, 0.035f);
        var moon = Hex("#eef3dc") * mare;
        var glow = Hex("#bfe6d6");
        var color = Color.Lerp(glow, moon, disc);
        color.a = r >= 1f ? 0f : Mathf.Clamp01(Mathf.Max(disc, halo));
        return color;
    }

    static float Blob(float u, float v, float cu, float cv, float radius)
    {
        var d2 = (u - cu) * (u - cu) + (v - cv) * (v - cv);
        return Mathf.Exp(-d2 / (2f * radius * radius));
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

    // Small bright core (#f6ffc2) inside a wide yellow-green glow (#e6ff7a).
    static Color FireflyPixel(float u, float v)
    {
        var dx = u - 0.5f;
        var dy = v - 0.5f;
        var r2 = (dx * dx + dy * dy) * 4f;
        var core = Mathf.Exp(-r2 / (2f * 0.09f * 0.09f));
        var glow = 0.7f * Mathf.Exp(-r2 / (2f * 0.3f * 0.3f));
        var color = Color.Lerp(Hex("#e6ff7a"), Hex("#f6ffc2"), core / Mathf.Max(0.0001f, core + glow));
        color.a = r2 >= 1f ? 0f : Mathf.Clamp01(core + glow);
        return color;
    }
}
