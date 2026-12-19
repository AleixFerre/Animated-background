using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static BackgroundSceneKit;

// Builds Assets/Scenes/Underwater.unity: open water lit from the surface, god rays, rocks
// and sand at the bottom corners, kelp at both edges, bubbles, two fish schools and a
// jellyfish. Everything visible is a primitive placeholder inside a slot (see
// Assets/Underwater/README.md); run again to rebuild from scratch.
public static class UnderwaterSceneBuilder
{
    const string Root = "Assets/Underwater";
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

    [MenuItem("Tools/Animated Background/Build Underwater Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- textures ("paint") ----------
        // Backdrop gradient, v = 0 looking down, v = 1 looking up (see LowSin/HighSin below).
        var waterTexture = SaveTexture(Root + "/Materials/T_WaterGradient.png", VerticalGradient(4, 256,
            (0.00f, "#041a2b"), (0.30f, "#062a40"), (0.36f, HorizonWater), (0.42f, "#093b57"), (0.72f, "#0e5a78"), (1.00f, "#127392")), mipmaps: false);
        var rayTexture = SaveTexture(Textures + "/PH_LightRay.png", Procedural(64, 256, RayPixel));
        var bubbleTexture = SaveTexture(Textures + "/PH_Bubble.png", Procedural(64, 64, BubblePixel));
        var glowTexture = SaveTexture(Textures + "/PH_SoftGlow.png", SoftDot(64, 0.3f));
        var sandTexture = SaveTexture(Textures + "/PH_SandRipples.png", Procedural(256, 256, SandPixel), wrap: TextureWrapMode.Repeat);
        var causticsTexture = SaveTexture(Textures + "/PH_Caustics.png", Caustics(256, 17), wrap: TextureWrapMode.Repeat);

        // ---------- materials ----------
        var backdropMaterial = ShaderMaterial(Root + "/Materials/M_WaterBackdrop.mat", "AnimatedBackground/UnderwaterBackdrop");
        backdropMaterial.SetTexture("_BaseMap", waterTexture);
        backdropMaterial.SetColor("_BaseColor", Color.white);
        backdropMaterial.SetFloat("_LowSin", -0.3f);
        backdropMaterial.SetFloat("_HighSin", 0.55f);

        var sandMaterial = LitMaterial(Materials + "/PH_Sand.mat", Color.white, 0.05f, texture: sandTexture);
        sandMaterial.SetTextureScale("_BaseMap", new Vector2(30f, 30f));
        var rockMaterial = LitMaterial(Materials + "/PH_Rock.mat", Hex("#062538"), 0.1f);
        var kelpStem = LitMaterial(Materials + "/PH_KelpStem.mat", Hex("#2a7f5f"), 0.15f);
        var kelpBladeA = LitMaterial(Materials + "/PH_KelpBladeA.mat", Hex("#2f8f6a"), 0.25f);
        var kelpBladeB = LitMaterial(Materials + "/PH_KelpBladeB.mat", Hex("#3aa077"), 0.25f);
        // Fish glow a little so they stay orange / pale blue under the cool light and the fog.
        var orangeBody = LitMaterial(Materials + "/PH_FishOrange.mat", Hex("#ffb45e"), 0.35f, emissionColor: Hex("#ffb45e"), emission: 0.5f);
        var orangeFin = LitMaterial(Materials + "/PH_FishOrangeFin.mat", Hex("#e8913a"), 0.3f, emissionColor: Hex("#e8913a"), emission: 0.4f);
        var blueBody = LitMaterial(Materials + "/PH_FishBlue.mat", Hex("#9ad7ff"), 0.35f, emissionColor: Hex("#9ad7ff"), emission: 0.45f);
        var blueFin = LitMaterial(Materials + "/PH_FishBlueFin.mat", Hex("#7fc0ee"), 0.3f, emissionColor: Hex("#7fc0ee"), emission: 0.35f);
        var jellyBell = TransparentUnlitMaterial(Materials + "/PH_JellyBell.mat", WithAlpha(Hex("#f2a6ff"), 0.5f), bothFaces: false);
        var jellyTentacle = TransparentUnlitMaterial(Materials + "/PH_JellyTentacle.mat", WithAlpha(Hex("#f2a6ff"), 0.3f));
        var jellyGlow = AdditiveMaterial(Materials + "/PH_JellyGlow.mat", glowTexture, WithAlpha(Hex("#f2a6ff", 1f), 0.4f));
        var rayMaterial = AdditiveMaterial(Materials + "/PH_LightRay.mat", rayTexture, Color.white);
        var bubbleMaterial = AdditiveMaterial(Materials + "/PH_Bubble.mat", bubbleTexture, WithAlpha(Hex("#cdefff"), 0.8f));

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
        var camera = SpoutCamera(rendering, CameraPosition, new Vector3(CameraPitch, 0f, 0f), FieldOfView, Hex(HorizonWater));
        camera.gameObject.AddComponent<CameraDrift>();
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
        var floor = Slot("SandFloor", seabed, out var floorPlaceholder);
        Primitive(PrimitiveType.Plane, "Sand", floorPlaceholder, sandMaterial, new Vector3(0f, 0f, 60f), Vector3.zero, new Vector3(24f, 1f, 16f));
        // Low dunes break the flat horizon line.
        Primitive(PrimitiveType.Sphere, "Dune_0", floorPlaceholder, sandMaterial, new Vector3(-3f, -1.2f, 22f), new Vector3(0f, 10f, 0f), new Vector3(22f, 3f, 10f));
        Primitive(PrimitiveType.Sphere, "Dune_1", floorPlaceholder, sandMaterial, new Vector3(14f, -1.4f, 32f), new Vector3(0f, -15f, 0f), new Vector3(26f, 4f, 12f));
        Primitive(PrimitiveType.Sphere, "Dune_2", floorPlaceholder, sandMaterial, new Vector3(-18f, -1.5f, 36f), new Vector3(0f, 20f, 0f), new Vector3(30f, 4.5f, 12f));

        // (position, scale, euler) of each boulder; sphere = rounded rock, cube = slab.
        Rocks(seabed, "Rocks_Left", rockMaterial, new[]
        {
            Rock(PrimitiveType.Sphere, -6.6f, 0.5f, 8.5f, 3.6f, 2.8f, 2.6f, 0f, 20f, 8f),
            Rock(PrimitiveType.Sphere, -4.6f, 0.1f, 7.6f, 1.9f, 1.2f, 1.6f, 0f, -10f, -6f),
            Rock(PrimitiveType.Cube, -7.9f, 1.2f, 10.2f, 1.7f, 4f, 1.6f, 4f, 25f, 10f),
            Rock(PrimitiveType.Sphere, -8.6f, 0.4f, 8.2f, 2.4f, 2f, 2f, 0f, 0f, 0f),
            Rock(PrimitiveType.Sphere, -3.8f, -0.1f, 9.5f, 1.1f, 0.7f, 1f, 0f, 30f, 0f),
        });
        Rocks(seabed, "Rocks_Right", rockMaterial, new[]
        {
            Rock(PrimitiveType.Sphere, 6.4f, 0.4f, 8.8f, 3.2f, 2.4f, 2.4f, 0f, -15f, -6f),
            Rock(PrimitiveType.Sphere, 4.5f, 0f, 7.8f, 1.5f, 1f, 1.3f, 0f, 15f, 5f),
            Rock(PrimitiveType.Cube, 7.8f, 1f, 10.5f, 1.9f, 3.4f, 1.8f, -3f, -20f, -12f),
            Rock(PrimitiveType.Sphere, 8.8f, 0.6f, 9f, 2.6f, 2.4f, 2.2f, 0f, 0f, 0f),
        });
        // Far rocks sink into the fog and give the floor some depth.
        Rocks(seabed, "Rocks_Far", rockMaterial, new[]
        {
            Rock(PrimitiveType.Sphere, -16f, 0.5f, 26f, 7f, 5f, 5f, 0f, 10f, 0f),
            Rock(PrimitiveType.Cube, -12.5f, 1f, 28f, 2.5f, 6f, 2.5f, 0f, 30f, 8f),
            Rock(PrimitiveType.Sphere, 17f, 0.5f, 30f, 8f, 6f, 5f, 0f, -10f, 0f),
            Rock(PrimitiveType.Sphere, 11f, 0f, 27f, 3.5f, 2.5f, 3f, 0f, 0f, 0f),
        });

        // ---------- kelp ----------
        var kelp = Group("Kelp");
        // (name, base, joints, joint length, width, lean per joint, seed)
        KelpStalk(kelp, "Kelp_L1", new Vector3(-6.4f, 1.6f, 9.2f), 11, 0.85f, 0.12f, 1.5f, 0.0f, kelpStem, kelpBladeA, kelpBladeB);
        KelpStalk(kelp, "Kelp_L2", new Vector3(-5f, 0f, 11.5f), 12, 0.9f, 0.11f, -1f, 1.7f, kelpStem, kelpBladeB, kelpBladeA);
        KelpStalk(kelp, "Kelp_L3", new Vector3(-8.4f, 0f, 12.5f), 13, 0.9f, 0.13f, 0.8f, 3.1f, kelpStem, kelpBladeA, kelpBladeB);
        KelpStalk(kelp, "Kelp_L4", new Vector3(-6.2f, 0f, 15.5f), 13, 0.95f, 0.12f, -0.6f, 4.4f, kelpStem, kelpBladeB, kelpBladeA);
        KelpStalk(kelp, "Kelp_R1", new Vector3(6f, 1.4f, 9.6f), 11, 0.85f, 0.12f, -1.4f, 0.9f, kelpStem, kelpBladeB, kelpBladeA);
        KelpStalk(kelp, "Kelp_R2", new Vector3(7.8f, 0f, 12f), 13, 0.9f, 0.13f, 1f, 2.5f, kelpStem, kelpBladeA, kelpBladeB);
        KelpStalk(kelp, "Kelp_R3", new Vector3(5.4f, 0f, 14f), 12, 0.95f, 0.11f, -0.8f, 5.2f, kelpStem, kelpBladeA, kelpBladeB);
        // Background kelp, mostly fog.
        KelpStalk(kelp, "Kelp_FarL", new Vector3(-13f, 0f, 24f), 16, 1.1f, 0.16f, 0.6f, 6.3f, kelpStem, kelpBladeA, kelpBladeB);
        KelpStalk(kelp, "Kelp_FarR", new Vector3(12.5f, 0f, 25f), 16, 1.1f, 0.16f, -0.7f, 7.7f, kelpStem, kelpBladeB, kelpBladeA);

        // ---------- life ----------
        var life = Group("Life");
        BuildBubbles(life, bubbleMaterial);
        // Orange school: near, above the person's head, left -> right.
        FishSchoolSlot(life, "FishSchool_Orange", new Vector3(0f, 6.8f, 12f), direction: 1f, count: 12, fishScale: 1f,
            spread: new Vector3(2.6f, 0.9f, 1.6f), orangeBody, orangeFin, seed: 4, pathLength: 26f,
            speed: new Vector2(1.0f, 1.3f), interval: new Vector2(14f, 26f), firstDelay: 2f, heightJitter: 0.5f);
        // Pale blue school: smaller, far in the fog, right -> left.
        FishSchoolSlot(life, "FishSchool_Blue", new Vector3(0f, 11f, 28f), direction: -1f, count: 18, fishScale: 0.75f,
            spread: new Vector3(3.5f, 1.2f, 2.5f), blueBody, blueFin, seed: 9, pathLength: 52f,
            speed: new Vector2(0.9f, 1.1f), interval: new Vector2(15f, 30f), firstDelay: 5f, heightJitter: 1f);
        BuildJellyfish(life, new Vector3(5.3f, 4.6f, 11f), jellyBell, jellyTentacle, jellyGlow);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- builders ----------

    // Each ray is a pivot at the surface with a long additive quad hanging below it,
    // tilted so the rays slant down to the right like the sunlight.
    static void BuildLightRays(Transform parent, Material material)
    {
        var slot = Slot("LightRays", parent, out var placeholder, new Vector3(0f, 22f, 0f));
        // (x, z, width, length, tilt)
        var rays = new[]
        {
            new Vector4(-24f, 34f, 5f, 34f), new Vector4(-16f, 30f, 3f, 30f), new Vector4(-10f, 38f, 6f, 36f),
            new Vector4(-3f, 32f, 2.5f, 22f), new Vector4(4f, 36f, 5f, 23f), new Vector4(11f, 30f, 3.5f, 30f),
            new Vector4(18f, 38f, 6f, 36f),
        };
        for (var i = 0; i < rays.Length; i++)
        {
            var r = rays[i];
            var pivot = Group($"Ray_{i:00}", placeholder, new Vector3(r.x, 0f, r.y));
            pivot.localEulerAngles = new Vector3(0f, 0f, 14f + (i % 3) * 3f);
            Primitive(PrimitiveType.Quad, "Shaft", pivot, material, new Vector3(0f, -r.w * 0.5f, 0f), Vector3.zero, new Vector3(r.z, r.w, 1f));
        }
        var pulse = slot.gameObject.AddComponent<LightRayPulse>();
        Set(pulse, "rayRoot", placeholder);
        Set(pulse, "tint", WithAlpha(Hex("#bfefff"), 0.32f));
    }

    static (PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler) Rock(PrimitiveType type,
        float x, float y, float z, float sx, float sy, float sz, float ex, float ey, float ez)
        => (type, new Vector3(x, y, z), new Vector3(sx, sy, sz), new Vector3(ex, ey, ez));

    static void Rocks(Transform parent, string name, Material material,
        (PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler)[] rocks)
    {
        Slot(name, parent, out var placeholder);
        for (var i = 0; i < rocks.Length; i++)
            Primitive(rocks[i].type, $"Rock_{i:00}", placeholder, material, rocks[i].position, rocks[i].euler, rocks[i].scale);
    }

    // A chain of joints, each a child of the previous one, with a stem segment and an
    // alternating blade on each. KelpSway on the slot bends the joints.
    static void KelpStalk(Transform parent, string name, Vector3 basePosition, int joints, float jointLength, float width,
        float lean, float seed, Material stem, Material bladeA, Material bladeB)
    {
        var slot = Slot(name, parent, out var placeholder, basePosition);
        var chain = new Transform[joints];
        var current = placeholder;
        for (var i = 0; i < joints; i++)
        {
            var joint = Group($"Joint_{i:00}", current, i == 0 ? Vector3.zero : new Vector3(0f, jointLength, 0f));
            joint.localEulerAngles = new Vector3(0f, 0f, lean);
            var w = width * Mathf.Lerp(1f, 0.55f, i / (float)(joints - 1));
            Primitive(PrimitiveType.Cylinder, "Stem", joint, stem, new Vector3(0f, jointLength * 0.5f, 0f), Vector3.zero,
                new Vector3(w, jointLength * 0.53f, w));
            if (i > 0)
            {
                var side = i % 2 == 0 ? 1f : -1f;
                var bladeLength = jointLength * Mathf.Lerp(1.3f, 0.9f, i / (float)joints);
                Primitive(PrimitiveType.Sphere, "Blade", joint, i % 3 == 0 ? bladeB : bladeA,
                    new Vector3(side * 0.22f, jointLength * 0.6f, 0f), new Vector3(0f, 0f, -side * 32f),
                    new Vector3(0.32f, bladeLength, 0.04f));
            }
            chain[i] = joint;
            current = joint;
        }
        var sway = slot.gameObject.AddComponent<KelpSway>();
        SetArray(sway, "joints", chain);
        Set(sway, "seed", seed);
        Set(sway, "period", 6.5f + seed % 2.5f);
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

    // Fish are laid out in an ellipsoid under the Placeholder; FishSchool keeps those
    // offsets and moves the whole Placeholder along the path.
    static void FishSchoolSlot(Transform parent, string name, Vector3 position, float direction, int count, float fishScale,
        Vector3 spread, Material body, Material fin, int seed, float pathLength, Vector2 speed, Vector2 interval,
        float firstDelay, float heightJitter)
    {
        var slot = Slot(name, parent, out var placeholder, position);
        var random = new System.Random(seed);
        float Next() => (float)random.NextDouble() * 2f - 1f;
        for (var i = 0; i < count; i++)
        {
            Vector3 offset;
            do offset = new Vector3(Next(), Next(), Next());
            while (offset.sqrMagnitude > 1f);
            var fish = Group($"Fish_{i:00}", placeholder, Vector3.Scale(offset, spread));
            fish.localScale = Vector3.one * fishScale * (0.85f + 0.3f * (float)random.NextDouble());
            Primitive(PrimitiveType.Sphere, "Body", fish, body, Vector3.zero, Vector3.zero, new Vector3(0.16f, 0.26f, 0.6f));
            Primitive(PrimitiveType.Cube, "Tail", fish, fin, new Vector3(0f, 0f, -0.36f), new Vector3(45f, 0f, 0f), new Vector3(0.02f, 0.17f, 0.17f));
            Primitive(PrimitiveType.Cube, "Dorsal", fish, fin, new Vector3(0f, 0.12f, -0.02f), new Vector3(45f, 0f, 0f), new Vector3(0.015f, 0.1f, 0.1f));
        }

        var school = slot.gameObject.AddComponent<FishSchool>();
        Set(school, "fishRoot", placeholder);
        Set(school, "direction", direction);
        Set(school, "pathLength", pathLength);
        Set(school, "speedRange", speed);
        Set(school, "intervalRange", interval);
        Set(school, "firstDelay", firstDelay);
        Set(school, "heightJitter", new Vector2(-heightJitter, heightJitter));
        Set(school, "seed", seed);
    }

    static void BuildJellyfish(Transform parent, Vector3 position, Material bell, Material tentacle, Material glow)
    {
        var slot = Slot("Jellyfish", parent, out var placeholder, position);
        var bellGo = Primitive(PrimitiveType.Sphere, "Bell", placeholder, bell, Vector3.zero, Vector3.zero, new Vector3(1.1f, 0.75f, 1.1f));
        Primitive(PrimitiveType.Quad, "Glow", placeholder, glow, new Vector3(0f, 0f, -0.1f), Vector3.zero, Vector3.one * 2f);
        // Thin tentacles around the rim, and three wider oral arms in the middle.
        for (var i = 0; i < 8; i++)
        {
            var a = i / 8f * Mathf.PI * 2f;
            var length = 1.1f + 0.35f * Mathf.Sin(i * 2.3f);
            Primitive(PrimitiveType.Cylinder, $"Tentacle_{i}", placeholder, tentacle,
                new Vector3(Mathf.Cos(a) * 0.42f, -length - 0.05f, Mathf.Sin(a) * 0.42f), new Vector3(0f, 0f, Mathf.Sin(i * 1.7f) * 6f),
                new Vector3(0.025f, length, 0.025f));
        }
        for (var i = 0; i < 3; i++)
            Primitive(PrimitiveType.Capsule, $"OralArm_{i}", placeholder, tentacle,
                new Vector3((i - 1) * 0.14f, -0.75f, 0f), new Vector3(0f, 0f, (i - 1) * 8f), new Vector3(0.12f, 0.6f, 0.12f));

        var drift = slot.gameObject.AddComponent<JellyfishDrift>();
        Set(drift, "bell", bellGo.transform);
    }

    // ---------- procedural textures ----------

    // Soft across, with a few faint streaks inside; bright at the top, gone at the bottom.
    static Color RayPixel(float u, float v)
    {
        var across = Mathf.Pow(Mathf.Sin(Mathf.PI * u), 2f);
        var streaks = 0.75f + 0.25f * Mathf.Sin(u * Mathf.PI * 6f + 0.8f);
        var along = Mathf.Pow(v, 1.8f);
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

    // Tileable sand: sand color with soft, slightly wavy ripples.
    static Color SandPixel(float u, float v)
    {
        var ripple = Mathf.Sin((u * 6f + 0.25f * Mathf.Sin(v * Mathf.PI * 4f)) * Mathf.PI * 2f);
        var grain = 0.15f * Mathf.Sin(u * Mathf.PI * 2f * 23f) * Mathf.Sin(v * Mathf.PI * 2f * 17f);
        return Color.Lerp(Hex("#264c50"), Hex("#34646b"), Mathf.Clamp01(0.5f + 0.4f * ripple + grain));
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
