using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/CozyRoom.unity: a warm lo-fi room at night seen from the front.
// Rainy city window on the left, potted plant on the floor, a shelf with books and a
// steaming mug on the right, a floor lamp in the corner and fairy lights across the top.
// Everything visible is a primitive placeholder inside a slot (see Assets/CozyRoom/README.md);
// run again to rebuild from scratch.
public static class CozyRoomSceneBuilder
{
    const string Root = "Assets/CozyRoom";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/CozyRoom.unity";

    // The wall's front face is the plane z = 0, the floor is y = 0. From 5.5 m away a 45 degree
    // lens sees about 8 m of wall, from the floor line (lower sixth of the frame) up to ~3.8 m.
    static readonly Vector3 CameraPosition = new(0f, 1.55f, -5.5f);

    // Window opening in the wall (left third of the frame, clear of the person's shoulders).
    const float WinLeft = -3.6f, WinRight = -1.6f, WinBottom = 1.0f, WinTop = 2.9f;
    const float WallDepth = 0.25f;

    [MenuItem("Tools/Animated Background/Build Cozy Room Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- placeholder textures ----------
        var cityTexture = SaveTexture(Textures + "/PH_CityNight.png", Procedural(512, 384, CityPixel));
        var glassTexture = SaveTexture(Textures + "/PH_WindowGlass.png", Procedural(64, 64, GlassPixel));
        var floorTexture = SaveTexture(Textures + "/PH_FloorBoards.png", Procedural(1024, 32, FloorPixel));
        var spineTexture = SaveTexture(Textures + "/PH_BookSpine.png", Procedural(16, 128, SpinePixel));
        var dropTexture = SaveTexture(Textures + "/PH_RainDrop.png", Procedural(32, 32, DropPixel));
        var puffTexture = SaveTexture(Textures + "/PH_SoftPuff.png", SoftDot(64, 0.3f));

        // ---------- placeholder materials (Lit: the real props will be lit too) ----------
        var wallMaterial = LitMaterial(Materials + "/PH_Wall.mat", Hex("#2b2136"), 0.1f);
        var baseboardMaterial = LitMaterial(Materials + "/PH_Baseboard.mat", Hex("#3a2c48"), 0.3f);
        var floorMaterial = LitMaterial(Materials + "/PH_Floor.mat", Color.white, 0.3f, texture: floorTexture);
        var frameMaterial = LitMaterial(Materials + "/PH_WindowFrame.mat", Hex("#4b3a58"), 0.3f);
        var sillMaterial = LitMaterial(Materials + "/PH_Windowsill.mat", Hex("#5c486b"), 0.3f);
        var glassMaterial = TransparentUnlitMaterial(Materials + "/PH_WindowGlass.mat", Color.white, glassTexture);
        var cityMaterial = UnlitMaterial(Materials + "/PH_CityNight.mat", Color.white, cityTexture);
        var rainMaterial = AdditiveMaterial(Materials + "/PH_RainDrop.mat", dropTexture, Hex("#b4ccff"));
        var potMaterial = LitMaterial(Materials + "/PH_Pot.mat", Hex("#b5654a"), 0.25f);
        var soilMaterial = LitMaterial(Materials + "/PH_Soil.mat", Hex("#2a1d1a"), 0.05f);
        var leafMaterial = LitMaterial(Materials + "/PH_Leaf.mat", Hex("#3f8f5f"), 0.35f);
        var leafDarkMaterial = LitMaterial(Materials + "/PH_LeafDark.mat", Hex("#2f6e4a"), 0.35f);
        var shelfMaterial = LitMaterial(Materials + "/PH_Shelf.mat", Hex("#5c486b"), 0.25f);
        var mugMaterial = LitMaterial(Materials + "/PH_Mug.mat", Hex("#e8e1d6"), 0.55f);
        var steamMaterial = AdditiveMaterial(Materials + "/PH_Steam.mat", puffTexture, Hex("#e8e1d6") * new Color(1f, 1f, 1f, 0.28f));
        var poleMaterial = LitMaterial(Materials + "/PH_LampPole.mat", Hex("#3b2f45"), 0.45f, 0.3f);
        var shadeMaterial = Emissive(LitMaterial(Materials + "/PH_LampShade.mat", Hex("#f0b56a"), 0.2f,
            emissionColor: Hex("#f0b56a"), emission: 0.9f));
        var haloMaterial = AdditiveMaterial(Materials + "/PH_LampHalo.mat", puffTexture, Hex("#f0b56a") * new Color(1f, 1f, 1f, 0.35f));
        var wireMaterial = LitMaterial(Materials + "/PH_FairyWire.mat", Hex("#241b2c"), 0.3f);
        // Bulb color and emission are set per bulb by CozyFairyLights; this is the at-rest look.
        var bulbMaterial = Emissive(LitMaterial(Materials + "/PH_FairyBulb.mat", Hex("#ffd27a"), 0.6f,
            emissionColor: Hex("#ffd27a"), emission: 0.8f));
        string[] bookColors = { "#d9825b", "#6b8fd6", "#e6c36a", "#8c6bb8", "#4fa38a", "#c46a8f" };
        var bookMaterials = new Material[bookColors.Length];
        for (var i = 0; i < bookColors.Length; i++)
            bookMaterials[i] = LitMaterial($"{Materials}/PH_Book_{i}.mat", Hex(bookColors[i]), 0.25f, texture: spineTexture);

        var profile = VolumeProfileAsset(Root + "/Settings/CozyRoomVolume.asset", p => DefaultPost(p, 0.9f, 1.1f, 0.22f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = SpoutCamera(rendering, CameraPosition, Vector3.zero, 45f, Hex("#1d1626"), farClip: 60f);
        // Indoors the drift is only a hint: enough for the city to slide behind the window.
        var drift = camera.gameObject.AddComponent<CameraDrift>();
        Set(drift, "yawAmplitude", 0.5f);
        Set(drift, "pitchAmplitude", 0.2f);
        GlobalVolume(rendering, profile);
        // Soft violet fill from the camera side so no part of the room falls to black between
        // the warm point lights; the ambient keeps the shadowed sides of props readable.
        DirectionalLight(rendering, "RoomFill", Hex("#9a86b8"), 0.5f, new Vector3(14f, 10f, 0f));
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Hex("#6a5c80");
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.reflectionIntensity = 0.3f;

        // ---------- room ----------
        var room = Group("Room");
        Slot("Wall", room, out var wallPlaceholder);
        // Four blocks around the window opening, so the city and rain really sit behind a hole.
        WallBlock(wallPlaceholder, "Left", wallMaterial, -8f, WinLeft, 0f, 5f);
        WallBlock(wallPlaceholder, "Right", wallMaterial, WinRight, 8f, 0f, 5f);
        WallBlock(wallPlaceholder, "BelowWindow", wallMaterial, WinLeft, WinRight, 0f, WinBottom);
        WallBlock(wallPlaceholder, "AboveWindow", wallMaterial, WinLeft, WinRight, WinTop, 5f);
        Primitive(PrimitiveType.Cube, "Baseboard", wallPlaceholder, baseboardMaterial,
            new Vector3(0f, 0.07f, -0.02f), Vector3.zero, new Vector3(16f, 0.14f, 0.04f));

        Slot("Floor", room, out var floorPlaceholder);
        Primitive(PrimitiveType.Cube, "Boards", floorPlaceholder, floorMaterial,
            new Vector3(0f, -0.05f, -3f), Vector3.zero, new Vector3(16f, 0.1f, 6.2f));

        // ---------- window ----------
        BuildWindow(frameMaterial, sillMaterial, glassMaterial, cityMaterial, rainMaterial);

        // ---------- plant ----------
        var plant = Group("Plant", null, new Vector3(-2.35f, 0f, -0.8f));
        Slot("Pot", plant, out var potPlaceholder);
        Primitive(PrimitiveType.Cylinder, "Body", potPlaceholder, potMaterial, new Vector3(0f, 0.21f, 0f), Vector3.zero, new Vector3(0.42f, 0.21f, 0.42f));
        Primitive(PrimitiveType.Cylinder, "Rim", potPlaceholder, potMaterial, new Vector3(0f, 0.43f, 0f), Vector3.zero, new Vector3(0.5f, 0.035f, 0.5f));
        Primitive(PrimitiveType.Cylinder, "Soil", potPlaceholder, soilMaterial, new Vector3(0f, 0.445f, 0f), Vector3.zero, new Vector3(0.44f, 0.01f, 0.44f));
        // The foliage slot's pivot is the top of the pot: that is where CozySway bends it.
        var foliage = Slot("Foliage", plant, out var foliagePlaceholder, new Vector3(0f, 0.44f, 0f));
        Leaves(foliagePlaceholder, leafMaterial, leafDarkMaterial);
        foliage.gameObject.AddComponent<CozySway>();

        // ---------- shelf ----------
        BuildShelf(shelfMaterial, bookMaterials, mugMaterial, steamMaterial);

        // ---------- floor lamp ----------
        BuildLamp(poleMaterial, shadeMaterial, haloMaterial);

        // ---------- fairy lights ----------
        BuildFairyLights(wireMaterial, bulbMaterial);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- builders ----------

    static void BuildWindow(Material frameMaterial, Material sillMaterial, Material glassMaterial,
        Material cityMaterial, Material rainMaterial)
    {
        var window = Group("Window");
        var width = WinRight - WinLeft;
        var height = WinTop - WinBottom;
        var center = new Vector3((WinLeft + WinRight) * 0.5f, (WinBottom + WinTop) * 0.5f, 0f);

        // Frame: a casing that sits on the wall around the opening, plus the sash bars inside it.
        Slot("WindowFrame", window, out var framePlaceholder, center);
        const float casing = 0.14f, bar = 0.07f;
        Primitive(PrimitiveType.Cube, "CasingLeft", framePlaceholder, frameMaterial,
            new Vector3(-width * 0.5f - casing * 0.5f + 0.04f, 0f, -0.03f), Vector3.zero, new Vector3(casing, height + 2f * casing - 0.08f, 0.08f));
        Primitive(PrimitiveType.Cube, "CasingRight", framePlaceholder, frameMaterial,
            new Vector3(width * 0.5f + casing * 0.5f - 0.04f, 0f, -0.03f), Vector3.zero, new Vector3(casing, height + 2f * casing - 0.08f, 0.08f));
        Primitive(PrimitiveType.Cube, "CasingTop", framePlaceholder, frameMaterial,
            new Vector3(0f, height * 0.5f + casing * 0.5f - 0.04f, -0.03f), Vector3.zero, new Vector3(width + 2f * casing - 0.08f, casing, 0.08f));
        Primitive(PrimitiveType.Cube, "BarVertical", framePlaceholder, frameMaterial,
            new Vector3(0f, 0f, 0.12f), Vector3.zero, new Vector3(bar, height, 0.06f));
        Primitive(PrimitiveType.Cube, "BarHorizontal", framePlaceholder, frameMaterial,
            new Vector3(0f, 0.12f, 0.12f), Vector3.zero, new Vector3(width, bar, 0.06f));
        Primitive(PrimitiveType.Quad, "Glass", framePlaceholder, glassMaterial,
            new Vector3(0f, 0f, 0.155f), Vector3.zero, new Vector3(width, height, 1f));

        var sill = Slot("Windowsill", window, out var sillPlaceholder, new Vector3(center.x, WinBottom, 0f));
        Primitive(PrimitiveType.Cube, "Board", sillPlaceholder, sillMaterial,
            new Vector3(0f, -0.04f, -0.12f), Vector3.zero, new Vector3(width + 0.5f, 0.08f, 0.4f));
        Primitive(PrimitiveType.Cube, "Apron", sillPlaceholder, sillMaterial,
            new Vector3(0f, -0.16f, -0.02f), Vector3.zero, new Vector3(width + 0.25f, 0.16f, 0.04f));

        // Night city plate 3 m behind the wall: big enough to fill the opening from any angle
        // the camera drift reaches, and far enough to slide a little against the frame.
        Slot("CityBackdrop", window, out var cityPlaceholder, new Vector3(-4f, 2.25f, 3f));
        Primitive(PrimitiveType.Quad, "Plate", cityPlaceholder, cityMaterial, Vector3.zero, Vector3.zero, new Vector3(6f, 4.5f, 1f));

        // Rain falls between the glass and the city; the wall around the opening hides
        // whatever falls outside the window, so the particles need no clipping of their own.
        var rain = NewParticles("Rain", window, new Vector3(-3.1f, 3.9f, 1.3f), new Vector3(90f, 0f, 0f), rainMaterial);
        var main = rain.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = 0.8f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 6.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.045f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.35f), new Color(1f, 1f, 1f, 0.8f));
        main.maxParticles = 400;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = rain.emission;
        emission.rateOverTime = 200f;
        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(4f, 1.8f, 0.01f);
        var velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = -0.7f;
        velocity.y = 0f;
        velocity.z = 0f;
        var renderer = rain.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 1f;

        // Dim cool light spilling in from the night outside.
        PointLight(window, "WindowLight", new Vector3(center.x + 0.2f, 1.5f, -1.2f), Hex("#7d9be0"), 1.6f, 3.5f);
    }

    static void BuildShelf(Material shelfMaterial, Material[] bookMaterials, Material mugMaterial, Material steamMaterial)
    {
        // Origin: the lower shelf's top surface, where it meets the wall. A shorter upper
        // shelf fills the space between the books and the fairy lights.
        var shelf = Group("Shelf", null, new Vector3(2f, 1.8f, 0f));
        const float upperY = 0.75f, upperX = -0.25f;
        Slot("ShelfBoard", shelf, out var boardPlaceholder);
        Board(boardPlaceholder, "Lower", shelfMaterial, new Vector3(0f, 0f, 0f), 1.8f);
        Board(boardPlaceholder, "Upper", shelfMaterial, new Vector3(upperX, upperY, 0f), 1.1f);

        // Books packed from the left end, varied in height and thickness; the last one leans.
        Slot("Books", shelf, out var booksPlaceholder);
        var random = new System.Random(7);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        var cursor = -0.86f;
        const int lowerBooks = 13;
        for (var i = 0; i < lowerBooks; i++)
        {
            var last = i == lowerBooks - 1;
            var thickness = Range(0.06f, 0.11f);
            var bookHeight = Range(0.3f, 0.46f);
            var x = cursor + thickness * 0.5f + (last ? 0.09f : 0f);
            Primitive(PrimitiveType.Cube, $"Book_{i:00}", booksPlaceholder, bookMaterials[(i * 5 + 2) % bookMaterials.Length],
                new Vector3(x, bookHeight * 0.5f - (last ? 0.015f : 0f), -0.14f), new Vector3(0f, 0f, last ? -16f : 0f),
                new Vector3(thickness, bookHeight, Range(0.19f, 0.24f)));
            cursor += thickness + 0.005f;
        }
        // Upper shelf: a small stack lying flat on the left, a few standing on the right.
        var stackY = upperY;
        for (var i = 0; i < 3; i++)
        {
            var thickness = Range(0.05f, 0.08f);
            Primitive(PrimitiveType.Cube, $"Stack_{i}", booksPlaceholder, bookMaterials[(i * 2 + 1) % bookMaterials.Length],
                new Vector3(upperX - 0.3f + Range(-0.02f, 0.02f), stackY + thickness * 0.5f, -0.14f), new Vector3(0f, Range(-6f, 6f), 0f),
                new Vector3(Range(0.32f, 0.4f), thickness, 0.22f));
            stackY += thickness;
        }
        cursor = upperX + 0.05f;
        for (var i = 0; i < 5; i++)
        {
            var thickness = Range(0.06f, 0.1f);
            var bookHeight = Range(0.28f, 0.38f);
            Primitive(PrimitiveType.Cube, $"Upper_{i}", booksPlaceholder, bookMaterials[(i * 4 + 3) % bookMaterials.Length],
                new Vector3(cursor + thickness * 0.5f, upperY + bookHeight * 0.5f, -0.14f), Vector3.zero,
                new Vector3(thickness, bookHeight, 0.21f));
            cursor += thickness + 0.005f;
        }

        var mug = Slot("Mug", shelf, out var mugPlaceholder, new Vector3(0.66f, 0f, -0.15f));
        Primitive(PrimitiveType.Cylinder, "Cup", mugPlaceholder, mugMaterial, new Vector3(0f, 0.08f, 0f), Vector3.zero, new Vector3(0.16f, 0.08f, 0.16f));
        Primitive(PrimitiveType.Cylinder, "Handle", mugPlaceholder, mugMaterial, new Vector3(0.095f, 0.08f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.09f, 0.014f, 0.09f));

        // Steam lives on the slot (not in Placeholder): it stays when the real mug arrives.
        var steam = NewParticles("Steam", mug, new Vector3(0f, 0.17f, 0f), new Vector3(-90f, 0f, 0f), steamMaterial);
        var main = steam.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 3.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.24f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.15f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 40;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = steam.emission;
        emission.rateOverTime = 3.5f;
        var shape = steam.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 6f;
        shape.radius = 0.03f;
        var size = steam.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(2.6f, AnimationCurve.Linear(0f, 0.35f, 1f, 1f));
        var color = steam.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        var rotation = steam.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
        var noise = steam.noise;
        noise.enabled = true;
        noise.strength = 0.035f;
        noise.frequency = 0.8f;
        noise.scrollSpeed = 0.2f;
        noise.quality = ParticleSystemNoiseQuality.Low;
    }

    static void BuildLamp(Material poleMaterial, Material shadeMaterial, Material haloMaterial)
    {
        var lamp = Slot("FloorLamp", null, out var placeholder, new Vector3(3.05f, 0f, -0.6f));
        Primitive(PrimitiveType.Cylinder, "Base", placeholder, poleMaterial, new Vector3(0f, 0.025f, 0f), Vector3.zero, new Vector3(0.36f, 0.025f, 0.36f));
        Primitive(PrimitiveType.Cylinder, "Pole", placeholder, poleMaterial, new Vector3(0f, 1.1f, 0f), Vector3.zero, new Vector3(0.04f, 1.1f, 0.04f));
        var shade = Primitive(PrimitiveType.Cylinder, "Shade", placeholder, shadeMaterial, new Vector3(0f, 2.38f, 0f), Vector3.zero, new Vector3(0.52f, 0.2f, 0.52f));

        // Light and halo are part of the effect, not of the prop: they stay after the swap.
        var light = PointLight(lamp, "LampLight", new Vector3(0f, 2.3f, 0.1f), Hex("#ffb766"), 3.5f, 6f);
        var halo = Primitive(PrimitiveType.Quad, "Halo", lamp, haloMaterial, new Vector3(0f, 2.38f, 0.3f), Vector3.zero, new Vector3(2.2f, 2.2f, 1f));

        var glow = lamp.gameObject.AddComponent<CozyLampGlow>();
        Set(glow, "lampLight", light);
        SetArray(glow, "emissive", new Object[] { shade.GetComponent<Renderer>() });
        Set(glow, "halo", halo.GetComponent<Renderer>());
    }

    static void BuildFairyLights(Material wireMaterial, Material bulbMaterial)
    {
        var fairy = Slot("FairyLights", null, out var placeholder, new Vector3(0f, 0f, -0.12f));
        const float halfSpan = 5f, top = 3.8f, sag = 0.6f;
        static Vector3 Point(float x) => new(x, top - sag * (1f - x / halfSpan * (x / halfSpan)), 0f);

        const int wireSegments = 40;
        for (var i = 0; i < wireSegments; i++)
        {
            var a = Point(Mathf.Lerp(-halfSpan, halfSpan, i / (float)wireSegments));
            var b = Point(Mathf.Lerp(-halfSpan, halfSpan, (i + 1) / (float)wireSegments));
            Segment(placeholder, $"Wire_{i:00}", wireMaterial, a, b, 0.014f);
        }

        const int bulbCount = 28;
        var bulbs = new Object[bulbCount];
        for (var i = 0; i < bulbCount; i++)
        {
            var p = Point(Mathf.Lerp(-halfSpan, halfSpan, (i + 0.5f) / bulbCount)) + new Vector3(0f, -0.06f, 0f);
            bulbs[i] = Primitive(PrimitiveType.Sphere, $"Bulb_{i:00}", placeholder, bulbMaterial, p, Vector3.zero,
                new Vector3(0.08f, 0.11f, 0.08f)).GetComponent<Renderer>();
        }

        // A few point lights stand in for the glow of the whole string on the wall.
        var lightsGroup = Group("Lights", fairy);
        var lights = new Object[4];
        for (var i = 0; i < lights.Length; i++)
        {
            var x = Mathf.Lerp(-3.6f, 3.6f, i / (float)(lights.Length - 1));
            lights[i] = PointLight(lightsGroup, $"StringLight_{i}", Point(x) + new Vector3(0f, -0.15f, -0.1f), Hex("#ffc98a"), 0.6f, 2.2f);
        }

        var twinkle = fairy.gameObject.AddComponent<CozyFairyLights>();
        SetArray(twinkle, "bulbs", bulbs);
        SetArray(twinkle, "lights", lights);
        Set(twinkle, "emission", 1f);
    }

    // ---------- small helpers this scene needs on top of the kit ----------

    // URP 17 only keeps _EMISSION on when the RealtimeDirectEmission GI flag is set (see
    // BaseShaderGUI.SetMaterialKeywords); the kit sets RealtimeEmissive only, so the keyword
    // gets stripped. Re-enable it here for the materials that must glow.
    static Material Emissive(Material material)
    {
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive | MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        material.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(material);
        return material;
    }

    // Wall shelf: a board whose top is at `top`, back edge on the wall, with two brackets.
    static void Board(Transform parent, string name, Material material, Vector3 top, float width)
    {
        Primitive(PrimitiveType.Cube, name, parent, material, top + new Vector3(0f, -0.03f, -0.15f), Vector3.zero, new Vector3(width, 0.06f, 0.3f));
        foreach (var x in new[] { -0.36f * width, 0.36f * width })
            Primitive(PrimitiveType.Cube, name + "Bracket", parent, material, top + new Vector3(x, -0.16f, -0.05f), Vector3.zero, new Vector3(0.04f, 0.22f, 0.1f));
    }

    static void WallBlock(Transform parent, string name, Material material, float xMin, float xMax, float yMin, float yMax)
    {
        Primitive(PrimitiveType.Cube, name, parent, material,
            new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, WallDepth * 0.5f), Vector3.zero,
            new Vector3(xMax - xMin, yMax - yMin, WallDepth));
    }

    // A fan of long flat leaves rising from the pivot, alternating two greens for depth.
    static void Leaves(Transform parent, Material light, Material dark)
    {
        var random = new System.Random(3);
        const int count = 11;
        for (var i = 0; i < count; i++)
        {
            var spread = Mathf.Lerp(-58f, 58f, i / (float)(count - 1)) + ((float)random.NextDouble() - 0.5f) * 10f;
            var length = Mathf.Lerp(0.95f, 0.55f, Mathf.Abs(spread) / 60f) + (float)random.NextDouble() * 0.12f;
            var pivot = Group($"Leaf_{i:00}", parent);
            pivot.localEulerAngles = new Vector3(((float)random.NextDouble() - 0.5f) * 30f, (float)random.NextDouble() * 180f, spread);
            Primitive(PrimitiveType.Sphere, "Blade", pivot, i % 2 == 0 ? light : dark,
                new Vector3(0f, length * 0.5f, 0f), Vector3.zero, new Vector3(0.19f, length, 0.05f));
        }
    }

    static void Segment(Transform parent, string name, Material material, Vector3 a, Vector3 b, float thickness)
    {
        var go = Primitive(PrimitiveType.Cylinder, name, parent, material, (a + b) * 0.5f, Vector3.zero,
            new Vector3(thickness, Vector3.Distance(a, b) * 0.5f + 0.004f, thickness));
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
    }

    static ParticleSystem NewParticles(string name, Transform parent, Vector3 position, Vector3 euler, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localEulerAngles = euler;
        var system = go.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return system;
    }

    static void SetArray(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        var property = so.FindProperty(field);
        property.arraySize = values.Length;
        for (var i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- procedural "paint" ----------

    static float Hash(float n) => Mathf.Repeat(Mathf.Sin(n * 127.1f + 311.7f) * 43758.5453f, 1f);

    // Night sky over two rows of building silhouettes; the front row has warm lit windows.
    // Only the middle of the plate (u 0.25-0.75, v 0.15-0.8) shows through the window.
    static Color CityPixel(float u, float v)
    {
        var color = Sample(new[] { (0f, "#2b3c66"), (0.3f, "#22355c"), (0.55f, "#1b2c50"), (1f, "#172745") }, v);

        // Back row: taller, slightly lighter, a few dim windows.
        var bx = u * 11f + 0.37f;
        var bi = Mathf.Floor(bx);
        var bf = bx - bi;
        var backTop = 0.42f + 0.2f * Hash(bi + 17f);
        if (v < backTop && bf > 0.06f && bf < 0.94f)
        {
            color = Hex("#142342");
            if (LitWindow(bf, v, bi + 50f, 4f, 60f, 0.12f)) color = Hex("#f2c46d", 0.55f);
        }

        // Front row: lower and darker, more lit windows.
        var fx = u * 8f;
        var fi = Mathf.Floor(fx);
        var ff = fx - fi;
        var frontTop = 0.28f + 0.2f * Hash(fi + 3f);
        if (v < frontTop && ff > 0.03f && ff < 0.97f)
        {
            color = Hex("#0f1b33");
            if (LitWindow(ff, v, fi, 5f, 48f, 0.3f) && v < frontTop - 0.03f) color = Hex("#f2c46d");
        }
        return color;
    }

    static bool LitWindow(float across, float v, float building, float columns, float rows, float share)
    {
        var cx = across * columns;
        var cy = v * rows;
        var inX = cx - Mathf.Floor(cx);
        var inY = cy - Mathf.Floor(cy);
        if (inX < 0.25f || inX > 0.75f || inY < 0.3f || inY > 0.75f) return false;
        return Hash(building * 31f + Mathf.Floor(cx) * 7f + Mathf.Floor(cy) * 13f) < share;
    }

    // Almost clear glass with two faint diagonal sheens.
    static Color GlassPixel(float u, float v)
    {
        var d = u + v;
        var sheen = 0.045f * Mathf.Exp(-Mathf.Pow((d - 0.75f) / 0.12f, 2f)) + 0.03f * Mathf.Exp(-Mathf.Pow((d - 1.05f) / 0.05f, 2f));
        var color = Hex("#b8ccff");
        color.a = 0.035f + sheen;
        return color;
    }

    // Floor boards running toward the camera: ~40 planks across 16 m with dark gaps.
    static Color FloorPixel(float u, float v)
    {
        var x = u * 40f;
        var plank = Mathf.Floor(x);
        var inPlank = x - plank;
        if (inPlank < 0.04f) return Hex("#120d18");
        return Color.Lerp(Hex("#1d1626"), Hex("#251c30"), Hash(plank + 5f));
    }

    // Book spine: the material color with two lighter bands near the ends.
    static Color SpinePixel(float u, float v)
    {
        var band = (v > 0.1f && v < 0.15f) || (v > 0.82f && v < 0.87f);
        var c = band ? 1f : 0.78f;
        return new Color(c, c, c, 1f);
    }

    // Raindrop: a soft-edged disc; the stretched-billboard renderer turns it into a streak.
    static Color DropPixel(float u, float v)
    {
        var x = u * 2f - 1f;
        var y = v * 2f - 1f;
        var r = Mathf.Sqrt(x * x + y * y);
        return new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0.35f, 1f, r));
    }
}
