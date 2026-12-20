using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/CozyRoom.unity: a warm lo-fi room at night seen from the front.
// Rainy city window on the left, potted plant on the floor, a shelf with books and a
// steaming cup on the right, a floor lamp in the corner and fairy lights across the top.
// Props are real models from Art/ (see Art/CREDITS.md); walls, floor, shelf boards and the
// window frame are simple boxes built here with real PBR textures. See
// Assets/CozyRoom/README.md; run again to rebuild from scratch.
public static class CozyRoomSceneBuilder
{
    const string Root = "Assets/CozyRoom";
    const string Art = Root + "/Art";
    const string ArtMaterials = Art + "/Materials";
    const string Generated = Root + "/Generated";
    const string ScenePath = "Assets/Scenes/CozyRoom.unity";

    // The wall's front face is the plane z = 0, the floor is y = 0. From 5.5 m away a 45 degree
    // lens sees about 8 m of wall, from the floor line (lower sixth of the frame) up to ~3.8 m.
    static readonly Vector3 CameraPosition = new(0f, 1.55f, -5.5f);

    // Window opening in the wall (left third of the frame, clear of the person's shoulders).
    const float WinLeft = -3.6f, WinRight = -1.6f, WinBottom = 1.0f, WinTop = 2.9f;
    const float WallDepth = 0.25f;

    // Surface materials shared by the builders below.
    sealed class Surfaces
    {
        public Material Wall, Skirting, Floor, Frame, ShelfWood;
    }

    [MenuItem("Tools/Animated Background/Build Cozy Room Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- generated effect textures (procedural, final) ----------
        var glassTexture = SaveTexture(Generated + "/WindowGlass.png", Procedural(64, 64, GlassPixel));
        var dropTexture = SaveTexture(Generated + "/RainDrop.png", Procedural(32, 32, DropPixel));
        var puffTexture = SaveTexture(Generated + "/SoftPuff.png", SoftDot(64, 0.3f));

        // ---------- surfaces: Poly Haven textures on builder geometry ----------
        // Wall: sprayed/painted plaster (Poly Haven beige_wall_002) at real scale (a 2048x512 map
        // covers 2.4 x 0.6 m), with its normal and roughness so grazing light shows the relief;
        // a large-scale stain map (painted_plaster_wall, blurred, low contrast) as a detail layer
        // at 3.7 m breaks up the repeat.
        var plaster = Tex(Art + "/Surfaces/wall_plaster_albedo_2k.jpg", maxSize: 2048);
        var plasterNormal = Tex(Art + "/Surfaces/wall_plaster_nor_2k.jpg", normal: true, maxSize: 2048);
        var plasterGloss = Tex(Art + "/Surfaces/wall_plaster_gloss_2k.png", alpha: true, linear: true, maxSize: 2048);
        var wallStains = Tex(Art + "/Surfaces/wall_stains_detail_1k.jpg", linear: true);
        var floorBoards = Tex(Art + "/Surfaces/wood_floor_diff_1k.jpg");
        var floorNormal = Tex(Art + "/Surfaces/wood_floor_nor_gl_1k.jpg", normal: true);
        var wood = Tex(Art + "/Surfaces/wood_table_001_diff_1k.jpg");
        var woodNormal = Tex(Art + "/Surfaces/wood_table_001_nor_gl_1k.jpg", normal: true);

        // Light tints only: the warm/cool colour comes from the lights, like in a real room at night.
        var surfaces = new Surfaces
        {
            Wall = WallMaterial(Lit("M_Wall", Hex("#bba79e"), 0.75f, plaster, plasterNormal, 1.5f), plasterGloss, wallStains),
            Skirting = Lit("M_Skirting", Hex("#b4a89c"), 0.5f),
            Floor = Lit("M_Floor", Hex("#8c6a5c"), 0.38f, floorBoards, floorNormal, 0.5f),
            Frame = Lit("M_WindowFrame", Hex("#c4a0a8"), 0.35f, wood, woodNormal, 0.4f),
            ShelfWood = Lit("M_ShelfWood", Hex("#f4d0bc"), 0.4f, wood, woodNormal, 0.5f),
        };

        var cityMaterial = UnlitMaterial(ArtMaterials + "/M_CityNight.mat", Hex("#a7a9cf"),
            Tex(Art + "/City/CityNight_Shanghai.jpg", wrap: TextureWrapMode.Clamp, maxSize: 2048));
        var glassMaterial = TransparentUnlitMaterial(Generated + "/WindowGlass.mat", Color.white, glassTexture);
        var rainMaterial = AdditiveMaterial(Generated + "/RainDrop.mat", dropTexture, Hex("#b4ccff"));
        var wispTexture = SaveTexture(Generated + "/SteamWisp.png", Procedural(128, 128, WispPixel));
        var steamMaterial = SteamMaterial(wispTexture);
        var haloMaterial = AdditiveMaterial(Generated + "/LampHalo.mat", puffTexture, Hex("#f0b56a") * new Color(1f, 1f, 1f, 0.35f));

        var bulbHaloMaterial = AdditiveMaterial(Generated + "/FairyHalo.mat", puffTexture, Hex("#ffd27a") * new Color(1f, 1f, 1f, 0.3f));

        var profile = VolumeProfileAsset(Root + "/Settings/CozyRoomVolume.asset", p => DefaultPost(p, 0.95f, 0.9f, 0.24f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        var camera = OutputCamera(rendering, CameraPosition, Vector3.zero, 45f, Hex("#1d1626"), farClip: 60f);
        // The camera stays perfectly still: the webcam cut-out sits on top of this image.
        GlobalVolume(rendering, profile);
        // The room is lit by its own lamps, so light falls off naturally from the lamp, the string
        // and the window. A faint violet fill and a dim night ambient only keep the darkest
        // corners from going black.
        DirectionalLight(rendering, "RoomFill", Hex("#a898c0"), 0.18f, new Vector3(14f, 10f, 0f));
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#5e5068");
        RenderSettings.ambientEquatorColor = Hex("#5a4852");
        RenderSettings.ambientGroundColor = Hex("#2e2428");
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.reflectionIntensity = 0.3f;

        // ---------- room ----------
        var room = Group("Room");
        var wall = Model(Group("Wall", room));
        // Four blocks around the window opening, so the city and rain really sit behind a hole.
        WallBlock(wall, "Left", surfaces.Wall, -8f, WinLeft, 0f, 5f);
        WallBlock(wall, "Right", surfaces.Wall, WinRight, 8f, 0f, 5f);
        WallBlock(wall, "BelowWindow", surfaces.Wall, WinLeft, WinRight, 0f, WinBottom);
        WallBlock(wall, "AboveWindow", surfaces.Wall, WinLeft, WinRight, WinTop, 5f);
        // Moulded skirting board (1 m profile stretched along the wall).
        InstantiateModel(Art + "/Room/Skirting.fbx", Group("Skirting", room), _ => surfaces.Skirting, Vector3.zero, 0f)
            .transform.localScale = new Vector3(16f, 1f, 1f);

        var floor = Model(Group("Floor", room));
        Box(floor, "Boards", surfaces.Floor, new Vector3(0f, -0.05f, -3f), new Vector3(16f, 0.1f, 6.2f), 1.6f);

        // ---------- window ----------
        BuildWindow(surfaces.Frame, glassMaterial, cityMaterial, rainMaterial);

        // ---------- plant (Poly Haven potted_plant_02, split into pot and leaves) ----------
        var plant = Group("Plant", null, new Vector3(-2.35f, 0f, -0.8f));
        plant.localScale = Vector3.one * 1.15f;
        var plantMaterials = new Dictionary<string, Material>
        {
            ["potted_plant_02_pot"] = Lit("M_PlantPot", Hex("#d8b8a8"), 0.25f,
                Tex(Art + "/Plant/Textures/PottedPlant_Pot_diff.jpg"), Tex(Art + "/Plant/Textures/PottedPlant_Pot_nor.jpg", normal: true)),
            ["potted_plant_02_leaves"] = Cutout(Lit("M_PlantLeaves", Hex("#c8dcc0"), 0.3f,
                Tex(Art + "/Plant/Textures/PottedPlant_Leaves_diff.png", alpha: true), Tex(Art + "/Plant/Textures/PottedPlant_Leaves_nor.jpg", normal: true))),
        };
        InstantiateModel(Art + "/Plant/PottedPlant_Pot.fbx", Group("Pot", plant), plantMaterials, Vector3.zero, 160f);
        // The foliage slot's pivot is the soil level: that is where CozySway bends it.
        var foliage = Group("Foliage", plant, new Vector3(0f, 0.405f, 0f));
        InstantiateModel(Art + "/Plant/PottedPlant_Leaves.fbx", foliage, plantMaterials, Vector3.zero, 160f);
        foliage.gameObject.AddComponent<CozySway>();

        // ---------- shelf ----------
        BuildShelf(surfaces.ShelfWood, steamMaterial);

        // ---------- floor lamp ----------
        BuildLamp(haloMaterial);

        // ---------- fairy lights ----------
        BuildFairyLights(bulbHaloMaterial);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- builders ----------

    static void BuildWindow(Material frameMaterial, Material glassMaterial, Material cityMaterial, Material rainMaterial)
    {
        var window = Group("Window");
        var width = WinRight - WinLeft;
        var height = WinTop - WinBottom;
        var center = new Vector3((WinLeft + WinRight) * 0.5f, (WinBottom + WinTop) * 0.5f, 0f);

        // Frame: a casing that sits on the wall around the opening, plus the sash bars inside it.
        var frame = Model(Group("WindowFrame", window, center));
        const float casing = 0.14f, bar = 0.07f;
        Box(frame, "CasingLeft", frameMaterial, new Vector3(-width * 0.5f - casing * 0.5f + 0.04f, 0f, -0.03f), new Vector3(casing, height + 2f * casing - 0.08f, 0.08f), 1f);
        Box(frame, "CasingRight", frameMaterial, new Vector3(width * 0.5f + casing * 0.5f - 0.04f, 0f, -0.03f), new Vector3(casing, height + 2f * casing - 0.08f, 0.08f), 1f);
        Box(frame, "CasingTop", frameMaterial, new Vector3(0f, height * 0.5f + casing * 0.5f - 0.04f, -0.03f), new Vector3(width + 2f * casing - 0.08f, casing, 0.08f), 1f);
        Box(frame, "BarVertical", frameMaterial, new Vector3(0f, 0f, 0.12f), new Vector3(bar, height, 0.06f), 1f);
        Box(frame, "BarHorizontal", frameMaterial, new Vector3(0f, 0.12f, 0.12f), new Vector3(width, bar, 0.06f), 1f);
        Primitive(PrimitiveType.Quad, "Glass", frame, glassMaterial, new Vector3(0f, 0f, 0.155f), Vector3.zero, new Vector3(width, height, 1f));

        var sill = Model(Group("Windowsill", window, new Vector3(center.x, WinBottom, 0f)));
        Box(sill, "Board", frameMaterial, new Vector3(0f, -0.04f, -0.12f), new Vector3(width + 0.5f, 0.08f, 0.4f), 1f);
        Box(sill, "Apron", frameMaterial, new Vector3(0f, -0.16f, -0.02f), new Vector3(width + 0.25f, 0.16f, 0.04f), 1f);

        // Night city plate 3 m behind the wall: big enough to fill the opening from any angle
        // the camera sees through the opening.
        var city = Model(Group("CityBackdrop", window, new Vector3(-4f, 2.25f, 3f)));
        Primitive(PrimitiveType.Quad, "Plate", city, cityMaterial, Vector3.zero, Vector3.zero, new Vector3(6f, 4.5f, 1f));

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
        PointLight(window, "WindowLight", new Vector3(center.x + 0.2f, 1.5f, -1.2f), Hex("#7d9be0"), 1.8f, 3.8f);
    }

    static void BuildShelf(Material wood, Material steamMaterial)
    {
        // Origin: the lower shelf's top surface, where it meets the wall. A shorter upper
        // shelf fills the space between the books and the fairy lights.
        var shelf = Group("Shelf", null, new Vector3(2f, 1.8f, 0f));
        const float upperY = 0.75f, upperX = -0.25f;
        var boards = Model(Group("ShelfBoard", shelf));
        Board(boards, "Lower", wood, new Vector3(0f, 0f, 0f), 1.8f);
        Board(boards, "Upper", wood, new Vector3(upperX, upperY, 0f), 1.1f);

        // Books: two runs and a small flat stack cut from Poly Haven's decorative_book_set_01;
        // each book keeps its own cover texture. Model origins are the left end of each run.
        var books = Group("Books", shelf);
        var bookMaterials = new Dictionary<string, Material>();
        Material BookMaterial(string name)
        {
            if (bookMaterials.TryGetValue(name, out var m)) return m;
            var cover = Tex($"{Art}/Books/Textures/{name}.jpg", wrap: TextureWrapMode.Clamp, maxSize: 512);
            return bookMaterials[name] = Lit($"Books/M_{name}", Hex("#e6dcd6"), 0.3f, cover);
        }
        var lower = InstantiateModel(Art + "/Books/Books_Lower.fbx", books, BookMaterial, new Vector3(-0.86f, 0f, -0.15f), 0f);
        lower.name = "Lower";
        var stack = InstantiateModel(Art + "/Books/Books_Stack.fbx", books, BookMaterial, new Vector3(upperX - 0.52f, upperY, -0.15f), 0f);
        stack.name = "Stack";
        var upper = InstantiateModel(Art + "/Books/Books_Upper.fbx", books, BookMaterial, new Vector3(upperX - 0.16f, upperY, -0.15f), 0f);
        upper.name = "Upper";

        // Teacup on its saucer (Poly Haven tea_set_01), at the free end of the lower shelf.
        var mug = Group("Mug", shelf, new Vector3(0.76f, 0f, -0.15f));
        var cupMaterial = Lit("M_Teacup", Hex("#f2e6dc"), 0.75f,
            Tex(Art + "/Teacup/Textures/Teacup_diff.jpg"), Tex(Art + "/Teacup/Textures/Teacup_nor.jpg", normal: true), 0.5f);
        // 1.5x: a real teacup is only ~15 px wide from the camera; this reads as a big mug.
        InstantiateModel(Art + "/Teacup/Teacup.fbx", mug, _ => cupMaterial, Vector3.zero, 200f).transform.localScale = Vector3.one * 1.5f;

        // Steam lives on the slot (not in the model): it rises from the cup's mouth.
        // Soft wisps that leave the cup quickly, slow down, widen, curl and fade out gradually.
        var steam = NewParticles("Steam", mug, new Vector3(0f, 0.15f, 0f), new Vector3(-90f, 0f, 0f), steamMaterial);
        var main = steam.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.16f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.07f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 60;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = steam.emission;
        emission.rateOverTime = 5f;
        var shape = steam.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 4f;
        shape.radius = 0.025f;
        var limit = steam.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.07f;
        limit.dampen = 0.04f;
        var size = steam.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(4.5f, new AnimationCurve(
            new Keyframe(0f, 0.25f), new Keyframe(0.4f, 0.65f), new Keyframe(1f, 1f)));
        var color = steam.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.12f), new GradientAlphaKey(0.55f, 0.4f),
                    new GradientAlphaKey(0.22f, 0.72f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        var rotation = steam.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);
        var noise = steam.noise;
        noise.enabled = true;
        noise.strength = new ParticleSystem.MinMaxCurve(0.08f, AnimationCurve.Linear(0f, 0.15f, 1f, 1f));
        noise.frequency = 1.6f;
        noise.scrollSpeed = 0.25f;
        noise.octaveCount = 2;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }

    static void BuildLamp(Material haloMaterial)
    {
        // Floor lamp modelled in Blender (no CC0 floor lamp exists on Poly Haven): weighted base,
        // thin pole, Poly Haven lightbulb in the socket, tapered drum shade (1.99-2.36 m) with
        // Poly Haven's rough_linen as both colour and emission map, so the weave glows through.
        var lamp = Group("FloorLamp", null, new Vector3(3.05f, 0f, -0.6f));
        var linen = Tex(Art + "/Surfaces/rough_linen_gray_1k.jpg");
        var linenNormal = Tex(Art + "/Surfaces/rough_linen_nor_gl_1k.jpg", normal: true);
        var stand = Lit("M_LampStand", Hex("#2a2624"), 0.55f, metallic: 0.7f);
        var shade = Glow(Lit("M_LampShade", Hex("#efe0c8"), 0.1f, linen, linenNormal, 0.5f), Hex("#ffa456"), 1.5f, linen);
        var inner = Glow(Lit("M_LampShadeInner", Hex("#efe0c8"), 0.1f, linen), Hex("#ffb870"), 2.6f, linen);
        var bulb = Glow(Lit("M_LampBulb", Hex("#fff2dc"), 0.8f), Hex("#fff0d8"), 4f);
        var byName = new Dictionary<string, Material>
        {
            ["lamp_metal"] = stand, ["lamp_shade"] = shade, ["lamp_shade_inner"] = inner, ["lamp_bulb"] = bulb,
        };
        var model = InstantiateModel(Art + "/FloorLamp/FloorLamp.fbx", lamp, byName, Vector3.zero, 0f);
        var glowing = new List<Object>();
        foreach (var r in model.GetComponentsInChildren<Renderer>())
            if (r.sharedMaterial != stand) glowing.Add(r);

        // Light and halo are part of the effect, not of the prop: they stay after a swap.
        // A drum shade throws a cone up and a cone down (the classic scallops on the wall) and
        // glows itself; the small point light is that glow on the nearby wall and shelf.
        var lights = new List<Object>
        {
            PointLight(lamp, "LampLight", new Vector3(0f, 2.18f, 0.05f), Hex("#ffb26a"), 2.2f, 3.2f),
            SpotLight(lamp, "LampUp", new Vector3(0f, 2.3f, 0f), new Vector3(-90f, 0f, 0f), Hex("#ffb468"), 9f, 4f, 125f, 70f),
            SpotLight(lamp, "LampDown", new Vector3(0f, 2.05f, 0f), new Vector3(90f, 0f, 0f), Hex("#ffb468"), 10f, 4.5f, 115f, 60f),
        };
        var halo = Primitive(PrimitiveType.Quad, "Halo", lamp, haloMaterial, new Vector3(0f, 2.18f, -0.1f), Vector3.zero, new Vector3(1.4f, 1.4f, 1f));

        var glow = lamp.gameObject.AddComponent<CozyLampGlow>();
        SetArray(glow, "lampLights", lights.ToArray());
        SetArray(glow, "emissive", glowing.ToArray());
        Set(glow, "halo", halo.GetComponent<Renderer>());
    }

    static void BuildFairyLights(Material haloMaterial)
    {
        // A festoon string hung from five hooks just under the ceiling line: thin dark cable
        // sagging between hooks, with Poly Haven light bulbs hanging from small sockets.
        var fairy = Group("FairyLights", null, new Vector3(0f, 0f, -0.05f));
        const float hookY = 3.66f, sag = 0.22f, span = 2.5f, left = -5f;
        static float CableY(float x)
        {
            var t = Mathf.Repeat(x - left, span) / span;   // 0..1 between two hooks
            return hookY - sag * 4f * t * (1f - t);
        }

        var cableMaterial = Lit("M_FairyCable", Hex("#141114"), 0.35f);
        var points = new List<Vector3>();
        for (var x = left; x <= -left + 0.001f; x += 0.05f) points.Add(new Vector3(x, CableY(x), 0f));
        var cable = new GameObject("Cable");
        cable.transform.SetParent(fairy, false);
        cable.AddComponent<MeshFilter>().sharedMesh = Tube(points, 0.0045f, 6);
        var cableRenderer = cable.AddComponent<MeshRenderer>();
        cableRenderer.sharedMaterial = cableMaterial;
        cableRenderer.shadowCastingMode = ShadowCastingMode.Off;

        // Bulb color and emission are set per bulb by CozyFairyLights; this is the at-rest look.
        var glass = Emissive(LitMaterial(ArtMaterials + "/M_FestoonGlass.mat", Hex("#ffd27a"), 0.7f, emissionColor: Hex("#ffd27a"), emission: 1f));
        var socket = Lit("M_FestoonSocket", Hex("#161314"), 0.5f);
        var byName = new Dictionary<string, Material> { ["festoon_glass"] = glass, ["festoon_socket"] = socket };
        const int bulbCount = 24;
        var bulbs = new Object[bulbCount];
        var halos = new Object[bulbCount];
        var bulbsGroup = Group("Bulbs", fairy);
        for (var i = 0; i < bulbCount; i++)
        {
            var x = Mathf.Lerp(left + 0.2f, -left - 0.2f, i / (float)(bulbCount - 1));
            var bulb = Group($"Bulb_{i:00}", bulbsGroup, new Vector3(x, CableY(x), 0f));
            // 1.4x: festoon bulbs are ~10 cm, bigger than the household bulb the model is.
            var model = InstantiateModel(Art + "/FairyLights/FestoonBulb.fbx", bulb, byName, Vector3.zero, i * 37f);
            model.transform.localScale = Vector3.one * 1.4f;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                if (r.sharedMaterial == glass) bulbs[i] = r;
            halos[i] = Primitive(PrimitiveType.Quad, "Halo", bulb, haloMaterial, new Vector3(0f, -0.11f, -0.04f), Vector3.zero,
                new Vector3(0.5f, 0.5f, 1f)).GetComponent<Renderer>();
        }

        // A few point lights stand in for the glow of the whole string on the wall.
        var lightsGroup = Group("Lights", fairy);
        var lights = new Object[5];
        for (var i = 0; i < lights.Length; i++)
        {
            var x = Mathf.Lerp(-4f, 4f, i / (float)(lights.Length - 1));
            lights[i] = PointLight(lightsGroup, $"StringLight_{i}", new Vector3(x, CableY(x) - 0.12f, -0.18f), Hex("#ffc98a"), 0.45f, 1.9f);
        }

        var twinkle = fairy.gameObject.AddComponent<CozyFairyLights>();
        SetArray(twinkle, "bulbs", bulbs);
        SetArray(twinkle, "halos", halos);
        SetArray(twinkle, "lights", lights);
        Set(twinkle, "emission", 1.6f);
        Set(twinkle, "haloStrength", 0.45f);
    }

    // A round tube along a polyline (the light-string cable).
    static Mesh Tube(List<Vector3> points, float radius, int sides)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (var i = 0; i < points.Count; i++)
        {
            var forward = (points[Mathf.Min(i + 1, points.Count - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
            var side = Vector3.Cross(forward, Vector3.forward).normalized;
            var up = Vector3.Cross(side, forward);
            for (var k = 0; k < sides; k++)
            {
                var a = k * Mathf.PI * 2f / sides;
                vertices.Add(points[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
            }
            if (i == 0) continue;
            for (var k = 0; k < sides; k++)
            {
                int a0 = (i - 1) * sides + k, a1 = (i - 1) * sides + (k + 1) % sides, b0 = a0 + sides, b1 = a1 + sides;
                triangles.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
            }
        }
        var mesh = new Mesh { name = "Cable" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Light SpotLight(Transform parent, string name, Vector3 position, Vector3 euler, Color color, float intensity,
        float range, float outerAngle, float innerAngle)
    {
        var light = PointLight(parent, name, position, color, intensity, range);
        light.type = LightType.Spot;
        light.transform.localEulerAngles = euler;
        light.spotAngle = outerAngle;
        light.innerSpotAngle = innerAngle;
        return light;
    }

    // Emission (optionally through a map) on a Lit material.
    static Material Glow(Material material, Color color, float strength, Texture2D map = null)
    {
        material.SetColor("_EmissionColor", color * strength);
        material.SetTexture("_EmissionMap", map);
        return Emissive(material);
    }

    // ---------- real assets ----------

    // The slot's "Model" child, for geometry built here (boxes with real textures).
    static Transform Model(Transform slot) => Group("Model", slot);

    static GameObject InstantiateModel(string path, Transform slot, Dictionary<string, Material> materials, Vector3 position, float yaw) =>
        InstantiateModel(path, slot, name => materials[name], position, yaw);

    // Instantiates an imported model as the slot's "Model" child and swaps the FBX's own
    // materials (looked up by their name in the file) for the URP materials made here.
    static GameObject InstantiateModel(string path, Transform slot, System.Func<string, Material> material, Vector3 position, float yaw)
    {
        ConfigureModel(path);
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new System.Exception($"Model not found: {path}");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.name = "Model";
        go.transform.SetParent(slot, false);
        go.transform.localPosition = position;
        go.transform.localEulerAngles = new Vector3(0f, yaw, 0f);
        foreach (var renderer in go.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++) materials[i] = material(materials[i] != null ? materials[i].name : "");
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        return go;
    }

    static void ConfigureModel(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter ?? throw new System.Exception($"Not a model: {path}");
        if (!importer.importCameras && !importer.importLights && importer.animationType == ModelImporterAnimationType.None
            && !importer.importAnimation && importer.bakeAxisConversion) return;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.bakeAxisConversion = true;
        importer.SaveAndReimport();
    }

    static Texture2D Tex(string path, bool normal = false, bool alpha = false, TextureWrapMode wrap = TextureWrapMode.Repeat,
        int maxSize = 1024, bool linear = false)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter ?? throw new System.Exception($"Texture not found: {path}");
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.wrapMode != wrap || importer.maxTextureSize != maxSize
            || importer.alphaIsTransparency != alpha || importer.sRGBTexture != !(normal || linear))
        {
            importer.textureType = type;
            importer.sRGBTexture = !(normal || linear);
            importer.alphaIsTransparency = alpha;
            importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.wrapMode = wrap;
            importer.maxTextureSize = maxSize;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // URP Lit with an optional normal map, saved under Art/Materials.
    static Material Lit(string name, Color color, float smoothness, Texture2D baseMap = null, Texture2D normal = null,
        float normalScale = 1f, float metallic = 0f)
    {
        var material = LitMaterial($"{ArtMaterials}/{name}.mat", color, smoothness, metallic, texture: baseMap);
        material.SetTexture("_BumpMap", normal);
        material.SetFloat("_BumpScale", normalScale);
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Plaster wall extras: roughness variation (smoothness in the gloss map's alpha), the map's
    // real-world aspect, and a large-scale stain layer (detail albedo, x2 around mid grey).
    static Material WallMaterial(Material material, Texture2D gloss, Texture2D stains)
    {
        material.SetTexture("_MetallicGlossMap", gloss);
        material.SetFloat("_SmoothnessTextureChannel", 0f);
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.SetTextureScale("_BaseMap", new Vector2(1f / 2.4f, 1f / 0.6f));
        material.SetTexture("_DetailAlbedoMap", stains);
        material.SetFloat("_DetailAlbedoMapScale", 1f);
        material.SetTextureScale("_DetailAlbedoMap", new Vector2(1f / 3.7f, 1f / 3.7f));
        material.EnableKeyword("_DETAIL_MULX2");
        EditorUtility.SetDirty(material);
        return material;
    }

    // Steam: alpha-blended URP particles in a warm, lamp-lit white. Additive light disappears
    // against the lamp's bright patch of wall; a blended haze lightens whatever is behind it.
    static Material SteamMaterial(Texture2D wisp)
    {
        var material = ShaderMaterial(Generated + "/Steam.mat", "Universal Render Pipeline/Particles/Unlit");
        material.SetTexture("_BaseMap", wisp);
        material.SetColor("_BaseColor", new Color(1.25f, 1.15f, 1.04f, 0.7f));
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_Cull", 0f);
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Alpha-tested, double-sided (leaf cards).
    static Material Cutout(Material material)
    {
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.45f);
        material.SetFloat("_Cull", 0f);
        BaseShaderGUI.SetMaterialKeywords(material);
        EditorUtility.SetDirty(material);
        return material;
    }

    // A box whose UVs are in world meters / tile on every face, so a texture keeps the same
    // scale across differently sized boxes and lines up between neighbours (the wall blocks).
    static void Box(Transform parent, string name, Material material, Vector3 center, Vector3 size, float tile)
    {
        var go = Primitive(PrimitiveType.Cube, name, parent, material, center, Vector3.zero, size);
        var source = go.GetComponent<MeshFilter>().sharedMesh;
        var vertices = source.vertices;
        var normals = source.normals;
        var uv = new Vector2[vertices.Length];
        var origin = parent.position + center;
        for (var i = 0; i < vertices.Length; i++)
        {
            var p = origin + Vector3.Scale(vertices[i], size);
            var n = normals[i];
            uv[i] = Mathf.Abs(n.z) > 0.5f ? new Vector2(p.x, p.y)
                : Mathf.Abs(n.x) > 0.5f ? new Vector2(p.z, p.y)
                : new Vector2(p.x, p.z);
            uv[i] /= tile;
        }
        var mesh = Object.Instantiate(source);
        mesh.name = name;
        mesh.uv = uv;
        mesh.RecalculateTangents();
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    // ---------- small helpers this scene needs on top of the kit ----------

    // URP 17 only keeps _EMISSION on when the RealtimeDirectEmission GI flag is set (see
    // BaseShaderGUI.SetMaterialKeywords); the kit sets RealtimeIndirectEmission only, so the keyword
    // gets stripped. Re-enable it here for the materials that must glow.
    static Material Emissive(Material material)
    {
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission | MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        material.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(material);
        return material;
    }

    // Wall shelf: a board whose top is at `top`, back edge on the wall, with two brackets.
    static void Board(Transform parent, string name, Material wood, Vector3 top, float width)
    {
        Box(parent, name, wood, top + new Vector3(0f, -0.03f, -0.15f), new Vector3(width, 0.06f, 0.3f), 0.8f);
        foreach (var x in new[] { -0.36f * width, 0.36f * width })
            Box(parent, name + "Bracket", wood, top + new Vector3(x, -0.16f, -0.05f), new Vector3(0.04f, 0.22f, 0.1f), 0.8f);
    }

    static void WallBlock(Transform parent, string name, Material material, float xMin, float xMax, float yMin, float yMax)
    {
        Box(parent, name, material, new Vector3((xMin + xMax) * 0.5f, (yMin + yMax) * 0.5f, WallDepth * 0.5f),
            new Vector3(xMax - xMin, yMax - yMin, WallDepth), 1f);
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

    // ---------- procedural "paint" for the effects ----------

    // Almost clear glass with two faint diagonal sheens.
    static Color GlassPixel(float u, float v)
    {
        var d = u + v;
        var sheen = 0.045f * Mathf.Exp(-Mathf.Pow((d - 0.75f) / 0.12f, 2f)) + 0.03f * Mathf.Exp(-Mathf.Pow((d - 1.05f) / 0.05f, 2f));
        var color = Hex("#b8ccff");
        color.a = 0.035f + sheen;
        return color;
    }

    // Steam wisp: a soft blob broken up by two octaves of noise, fading to nothing at the edge.
    static Color WispPixel(float u, float v)
    {
        var x = u * 2f - 1f;
        var y = v * 2f - 1f;
        var r = Mathf.Sqrt(x * x + y * y);
        var falloff = 1f - Mathf.SmoothStep(0.15f, 1f, r);
        var n = 0.65f * Mathf.PerlinNoise(u * 3.1f + 7.3f, v * 3.1f + 1.7f) + 0.35f * Mathf.PerlinNoise(u * 7.7f + 3.1f, v * 7.7f + 9.4f);
        var wisp = Mathf.Clamp01((n - 0.28f) * 1.9f);
        return new Color(1f, 1f, 1f, falloff * falloff * wisp);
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
