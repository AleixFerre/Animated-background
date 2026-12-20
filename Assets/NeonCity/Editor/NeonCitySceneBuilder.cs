using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static BackgroundSceneKit;

// Builds Assets/Scenes/NeonCity.unity: a night skyline seen from a high apartment window.
// Two rows of real skyscraper meshes (Art/Buildings) with procedural windows, hover cars with
// light trails, a flickering "24H" neon sign and the dark interior window frame and walnut sill
// with two potted plants in front. Each element is a slot whose "Model" child holds the asset
// (see Assets/NeonCity/README.md and Art/CREDITS.md); run again to rebuild.
public static class NeonCitySceneBuilder
{
    const string Root = "Assets/NeonCity";
    const string Art = Root + "/Art";
    const string ArtMaterials = Art + "/Materials";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/NeonCity.unity";
    const string WindowShader = "NeonCity/BuildingWindows";

    // Skyscrapers: 100 units tall above their origin, with the base stretched 300 units down so
    // any of them reaches below the sill at any scale. Facade data baked in UVs for the shader.
    static readonly string[] Towers =
    {
        Art + "/Buildings/Tower_Spire.fbx", Art + "/Buildings/Tower_Deco.fbx", Art + "/Buildings/Tower_Stepped.fbx",
        Art + "/Buildings/Tower_Pointed.fbx", Art + "/Buildings/Tower_Block.fbx", Art + "/Buildings/Tower_Round.fbx",
    };
    const int Spire = 0, Deco = 1, Stepped = 2, Pointed = 3, Block = 4, Round = 5;
    const string MastModel = Art + "/Buildings/RadioMast.fbx";
    const string CarModel = Art + "/Vehicles/HoverCar.fbx";
    const string MonsteraModel = Art + "/Props/Houseplant_Monstera.fbx";
    const string SmallPlantModel = Art + "/Props/Houseplant_Small.fbx";
    const string RimShader = "NeonCity/RimSilhouette";
    const string WalnutTextures = Art + "/Surfaces";

    // The camera sits at the origin looking down +Z and never moves: the person's webcam is
    // still, so the room (window frame) must stay still around them too.
    const float FieldOfView = 40f;
    const float FrameDepth = 3.25f;
    const float SignScreenX = 0.865f, SignScreenY = 0.30f;
    const float CarScale = 1.4f;

    static readonly Color NeonPink = Hex("#ff5fd9");

    [MenuItem("Tools/Animated Background/Build Neon City Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        foreach (var path in Towers) ConfigureModel(path, false);
        ConfigureModel(MastModel, false);
        ConfigureModel(CarModel, true);
        ConfigureModel(MonsteraModel, true);
        ConfigureModel(SmallPlantModel, true);

        // ---------- generated textures (sky, glows) ----------
        // Sky quad: v 0.09..0.91 is on screen; the pink glow peaks just under the middle.
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#5e2158"), (0.40f, "#7a2a66"), (0.55f, "#3d1658"), (0.85f, "#120725"), (1.00f, "#120725")), mipmaps: false);
        var dotTexture = SaveTexture(Textures + "/PH_SoftDot.png", SoftDot(64));
        var lineTexture = SaveTexture(Textures + "/PH_SoftLine.png", Procedural(64, 16, SoftLinePixel));

        var skyMaterial = UnlitMaterial(Materials + "/PH_Sky.mat", Color.white, skyTexture);

        // ---------- materials for the real assets ----------
        // Windows: fewer lit than before and in clusters; every building varies its grid.
        var farMaterial = BuildingMaterial(ArtMaterials + "/M_BuildingsFar.mat", "#2a1543", "#2f1a4a",
            warm: 0.5f, cool: 0.5f, cell: new Vector2(2.8f, 3.8f), window: new Vector2(0.5f, 0.42f), margin: 0.8f,
            lit: 0.2f, coolFraction: 0.14f, dynamic: 0.02f, fog: "#7a2a66", fogTop: 16f, fogBottom: -65f, fogMax: 0.8f);
        var nearMaterial = BuildingMaterial(ArtMaterials + "/M_BuildingsNear.mat", "#170b2a", "#251543",
            warm: 0.95f, cool: 0.9f, cell: new Vector2(3.4f, 4.2f), window: new Vector2(0.55f, 0.5f), margin: 0.8f,
            lit: 0.27f, coolFraction: 0.16f, dynamic: 0.04f, fog: "#4a1a5e", fogTop: -16f, fogBottom: -60f, fogMax: 0.5f);
        var mastMaterial = UnlitMaterial(ArtMaterials + "/M_Mast.mat", Hex("#140a24"));
        var beaconMaterial = AdditiveMaterial(ArtMaterials + "/M_BeaconGlow.mat", dotTexture, Hdr("#ff3048", 3f));

        var tubeMaterial = AdditiveMaterial(Materials + "/PH_NeonTube.mat", lineTexture, Hdr("#ff5fd9", 1.2f));
        // Wide, faint copy of every tube: a hand-made halo that keeps the sign's pink (bloom on a
        // clipped core drifts to magenta).
        var haloMaterial = AdditiveMaterial(Materials + "/PH_NeonHalo.mat", lineTexture, Hdr("#ff5fd9", 0.3f));
        var glowMaterial = AdditiveMaterial(Materials + "/PH_NeonGlow.mat", dotTexture, Hdr("#ff5fd9", 0.6f));
        var backingMaterial = UnlitMaterial(Materials + "/PH_NeonBacking.mat", Hex("#12081c"));
        var reflectionMaterial = AdditiveMaterial(ArtMaterials + "/M_NeonReflection.mat", dotTexture, Hdr("#ff5fd9", 0.3f));

        var car = new CarLook
        {
            Body = LitMaterial(ArtMaterials + "/M_CarBody.mat", Hex("#3d3558"), 0.85f, 0.6f, Hdr("#3a2466", 1f), 0.8f),
            Trim = LitMaterial(ArtMaterials + "/M_CarTrim.mat", Hex("#0e0b16"), 0.5f, 0.3f),
            Glass = LitMaterial(ArtMaterials + "/M_CarGlass.mat", Hex("#06070d"), 0.95f, 0f, Hdr("#79e8ff", 1f), 0.25f),
            Headlight = LitMaterial(ArtMaterials + "/M_CarHeadlight.mat", Color.black, 0.5f, 0f, Hdr("#ffe9a8", 1f), 6f),
            TailLight = LitMaterial(ArtMaterials + "/M_CarTailLight.mat", Color.black, 0.5f, 0f, Hdr("#ff4f7a", 1f), 6f),
        };
        var warmGlow = AdditiveMaterial(ArtMaterials + "/M_CarGlowWarm.mat", dotTexture, Hdr("#ffe9a8", 2.5f));
        var pinkGlow = AdditiveMaterial(ArtMaterials + "/M_CarGlowPink.mat", dotTexture, Hdr("#ff8aa3", 2.5f));
        var warmTrail = AdditiveMaterial(ArtMaterials + "/M_CarTrailWarm.mat", lineTexture, Hdr("#ffe9a8", 1.4f));
        var pinkTrail = AdditiveMaterial(ArtMaterials + "/M_CarTrailPink.mat", lineTexture, Hdr("#ff8aa3", 1.4f));

        var frameMaterial = UnlitMaterial(ArtMaterials + "/M_WindowFrame.mat", Hex("#0a0612"));
        var frameEdgeMaterial = UnlitMaterial(ArtMaterials + "/M_WindowFrameEdge.mat", Hex("#1d1433"));
        var walnut = TexturedLit(ArtMaterials + "/M_SillWalnut.mat", WalnutTextures + "/smoked_walnut_veneer_diff_1k.jpg",
            WalnutTextures + "/smoked_walnut_veneer_nor_gl_1k.jpg", Hex("#6a5a70"), 0.6f, new Vector2(4f, 1.4f));
        // Plants drawn like the rest of the illustration: flat dark silhouettes with a neon rim on
        // the edges that face the light (violet window glow on the left, the pink sign on the right).
        var windowRim = new Vector4(0.3f, 0.5f, 1f, 0f);
        var signRim = new Vector4(0.9f, 0.6f, 0.5f, 0f);
        var leftLeaves = RimMaterial(ArtMaterials + "/M_PlantLeftLeaves.mat", "#0e0918", "#1f1033", Hdr("#c15ae0", 1.5f), windowRim, 2.2f);
        var leftPot = RimMaterial(ArtMaterials + "/M_PlantLeftPot.mat", "#09060f", "#150c22", Hdr("#8a3fb0", 0.8f), windowRim, 3f);
        var rightLeaves = RimMaterial(ArtMaterials + "/M_PlantRightLeaves.mat", "#100817", "#2c0d2a", Hdr("#ff5fd9", 1.8f), signRim, 2.2f);
        var rightPot = RimMaterial(ArtMaterials + "/M_PlantRightPot.mat", "#09060f", "#1e0c22", Hdr("#ff5fd9", 0.9f), signRim, 3f);

        // The scene has no sky: without this the Lit pieces would mirror Unity's default grey-blue
        // sky. Only the lights (neon spill, room fill) show on them.
        foreach (var m in new[] { car.Body, car.Trim, car.Glass, car.Headlight, car.TailLight, walnut })
            NoSkyReflections(m);

        // Stronger bloom than the other scenes: the neon and the car lights carry the mood.
        // Threshold 1 keeps the (sub-1) windows crisp and only blooms the HDR lights.
        // DefaultPost also turns off the pipeline's tonemapping and motion blur.
        var profile = VolumeProfileAsset(Root + "/Settings/NeonCityVolume.asset", p => DefaultPost(p, 1f, 1.6f, 0.3f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        OutputCamera(rendering, Vector3.zero, Vector3.zero, FieldOfView, Hex("#120725"));
        GlobalVolume(rendering, profile);
        // The room is dark: no skybox ambient, just a dim violet bounce so the Lit interior
        // pieces and the hover cars keep their shape.
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Hex("#2a1f45");
        RenderSettings.skybox = null;
        // City glow from outside (back-lights the plants), the neon's pink spill on the sill, and
        // a faint violet fill from the room so the sill and plants aren't flat black. The glow, the
        // neon spill and a violet window glow on the left cast soft shadows towards the camera so
        // each plant sits on the sill (the room fill's would fall hidden behind the pots).
        DirectionalLight(rendering, "CityGlow", Hex("#7a2a66"), 0.3f, new Vector3(10f, 180f, 0f), shadows: true);
        var spill = PointLight(rendering, "NeonSpill", ScreenToWorld(0.86f, 0.62f, 3.4f), NeonPink, 2.2f, 2.6f, shadows: true);
        PointLight(rendering, "WindowGlowLeft", ScreenToWorld(0.16f, 0.66f, 3.45f), Hex("#9a4fd0"), 1.6f, 2.4f, shadows: true);
        PointLight(rendering, "RoomFill", new Vector3(0f, 0.3f, 1.2f), Hex("#7d62b8"), 1.2f, 5f);

        // ---------- sky ----------
        var sky = Group("Sky");
        Slot("SkyBackdrop", sky, out var skyPlaceholder, new Vector3(0f, 0f, 900f));
        Primitive(PrimitiveType.Quad, "Gradient", skyPlaceholder, skyMaterial, Vector3.zero, Vector3.zero, new Vector3(1400f, 800f, 1f));

        // ---------- city ----------
        var city = Group("City");
        BuildFarBuildings(city, farMaterial);
        var signTower = BuildNearBuildings(city, nearMaterial, mastMaterial, beaconMaterial);
        var sign = BuildNeonSign(city, signTower, tubeMaterial, haloMaterial, glowMaterial, backingMaterial);

        // ---------- traffic ----------
        var traffic = Group("Traffic");
        // (screen y of the lane, depth, left-to-right?, first delay). Warm headlights fly
        // left to right, red-pink tail lights right to left. Far lanes pass behind the near
        // buildings; all lanes stay above the person's head.
        Car(traffic, "FlyingCar_01", 0.22f, 150f, true, 1f, car, warmGlow, warmTrail, "#ffe9a8", "#ffb36b");
        Car(traffic, "FlyingCar_02", 0.31f, 175f, false, 4f, car, pinkGlow, pinkTrail, "#ff8aa3", "#ff4f7a");
        Car(traffic, "FlyingCar_03", 0.38f, 320f, true, 7f, car, warmGlow, warmTrail, "#ffe9a8", "#ffb36b");
        Car(traffic, "FlyingCar_04", 0.14f, 300f, false, 9.5f, car, pinkGlow, pinkTrail, "#ff8aa3", "#ff4f7a");
        Car(traffic, "FlyingCar_05", 0.27f, 380f, false, 13f, car, pinkGlow, pinkTrail, "#ff8aa3", "#ff4f7a");

        // ---------- interior ----------
        var interior = Group("Interior");
        BuildWindowFrame(interior, frameMaterial, frameEdgeMaterial);
        BuildSill(interior, walnut);
        var reflection = BuildNeonReflection(interior, reflectionMaterial);
        // Plants on the sill corners, outside the mullions so they never touch the person.
        Plant(interior, "Plant_Left", MonsteraModel, 0.085f, 2.75f, 0.5f, 25f,
            new[] { ("Plant_Green", leftLeaves), ("Black", leftPot), ("Brown", leftPot) });
        Plant(interior, "Plant_Right", SmallPlantModel, 0.925f, 2.6f, 0.5f, 200f,
            new[] { ("Plant_Green", rightLeaves), ("Black", rightPot), ("Brown", rightPot) });

        var flicker = sign.gameObject.AddComponent<CityNeonFlicker>();
        SetArray(flicker, "extraRenderers", reflection);
        SetArray(flicker, "lights", spill);

        PreviewCanvas();
        SaveScene(scene, ScenePath);
        Debug.Log($"Built {ScenePath}");
    }

    // ---------- layout ----------

    // Screen position (x left->right, y top->bottom, 0..1) at a depth -> world point.
    // Lets the layout below be written against the frame and the person sitting in it.
    static Vector3 ScreenToWorld(float sx, float sy, float depth)
    {
        var halfHeight = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * depth;
        var halfWidth = halfHeight * 16f / 9f;
        return new Vector3((sx * 2f - 1f) * halfWidth, (1f - sy * 2f) * halfHeight, depth);
    }

    static float ScreenWidth(float fraction, float depth) =>
        fraction * 2f * Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * depth * 16f / 9f;

    // A slot whose content is real assets: the "Model" child instead of a "Placeholder".
    static Transform ModelSlot(string name, Transform parent, Vector3 position = default)
    {
        var slot = Slot(name, parent, out var placeholder, position);
        Object.DestroyImmediate(placeholder.gameObject);
        return slot;
    }

    static void BuildFarBuildings(Transform parent, Material material)
    {
        var model = Group("Model", ModelSlot("Buildings_Far", parent));
        // Tall and many, but lower in the middle so the sky stays open above the head.
        var random = new System.Random(24);
        float Next(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        var x = -340f;
        for (var i = 0; x < 340f; i++)
        {
            var width = Next(14f, 30f);
            var depth = Next(430f, 480f);
            var center = x + width * 0.5f;
            var calm = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 150f, Mathf.Abs(center))));
            var top = Next(25f, 125f) * calm;
            var tower = random.Next(Towers.Length);
            Building(model, $"Tower_{i:00}", Towers[tower], material, center, width, top, depth, 90f * random.Next(4));
            x += width + Next(-4f, 4f);
        }
    }

    // Returns the renderer of the tower that carries the sign.
    static Renderer BuildNearBuildings(Transform parent, Material material, Material mastMaterial, Material beaconMaterial)
    {
        var model = Group("Model", ModelSlot("Buildings_Near", parent));
        // (screen x, screen width, top in screen y, depth), model, turn. Tall at the sides, low
        // in the middle behind the person; the tall block at x 0.86 carries the neon sign.
        var towers = new (Vector4 t, int model, float yaw)[]
        {
            (new Vector4(0.04f, 0.10f, 0.07f, 215f), Pointed, 0f), (new Vector4(0.13f, 0.09f, 0.27f, 240f), Stepped, 0f),
            (new Vector4(0.21f, 0.07f, 0.12f, 205f), Spire, 0f), (new Vector4(0.31f, 0.10f, 0.40f, 250f), Block, 180f),
            (new Vector4(0.42f, 0.08f, 0.47f, 265f), Deco, 0f), (new Vector4(0.53f, 0.09f, 0.53f, 255f), Round, 0f),
            (new Vector4(0.63f, 0.08f, 0.42f, 245f), Spire, 90f), (new Vector4(0.71f, 0.08f, 0.26f, 225f), Deco, 90f),
            (new Vector4(0.86f, 0.15f, 0.08f, 200f), Block, 0f), (new Vector4(0.985f, 0.08f, 0.18f, 230f), Pointed, 90f),
        };
        Renderer signTower = null;
        for (var i = 0; i < towers.Length; i++)
        {
            var (t, index, yaw) = towers[i];
            var front = t.w - 15f;
            var top = ScreenToWorld(t.x, t.z, front);
            var renderer = Building(model, $"Tower_{i:00}", Towers[index], material, top.x, ScreenWidth(t.y, front), top.y, front, yaw);
            if (i == 8) signTower = renderer;
        }

        // Radio mast with a red beacon on the sign tower's roof.
        var b = signTower.bounds;
        var roof = RayHit(signTower, new Ray(new Vector3(b.center.x - b.extents.x * 0.3f, b.max.y + 50f, b.center.z), Vector3.down));
        var mast = Instance(model, MastModel, "RadioMast");
        mast.transform.localScale = Vector3.one * (34f / MeshOf(mast).bounds.size.y);
        mast.transform.position = roof;
        foreach (var r in mast.GetComponentsInChildren<Renderer>()) Assign(r, mastMaterial);
        var tip = mast.GetComponentInChildren<Renderer>().bounds.max.y;
        Primitive(PrimitiveType.Quad, "BeaconGlow", model, beaconMaterial, new Vector3(roof.x, tip, roof.z - 1f), Vector3.zero, Vector3.one * 5f);
        return signTower;
    }

    // Instantiates a tower model, scaled uniformly so it is `width` wide, with its top at `topY`
    // and its front face at `frontZ`.
    static Renderer Building(Transform parent, string name, string modelPath, Material material, float centerX, float width,
        float topY, float frontZ, float yaw)
    {
        var go = Instance(parent, modelPath, name);
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var renderer = go.GetComponentInChildren<Renderer>();
        Assign(renderer, material);
        go.transform.localScale = Vector3.one * (width / renderer.bounds.size.x);
        var b = renderer.bounds;
        go.transform.position += new Vector3(centerX - b.center.x, topY - b.max.y, frontZ - b.min.z);
        return renderer;
    }

    // "24H" in seven-segment strokes of soft additive quads, on a dark backing panel, framed by
    // a thinner tube, with a wide soft glow washing the wall. Sits just in front of the sign
    // tower's facade, wherever the real mesh puts it. CityNeonFlicker goes on the slot.
    static Transform BuildNeonSign(Transform parent, Renderer tower, Material tube, Material halo, Material glow, Material backing)
    {
        var facade = RayHit(tower, new Ray(Vector3.zero, ScreenToWorld(SignScreenX, SignScreenY, 1f).normalized));
        var center = ScreenToWorld(SignScreenX, SignScreenY, facade.z - 1.5f);
        var slot = Slot("NeonSign_24H", parent, out var placeholder, center);

        const float charWidth = 6f, charHeight = 10f, stroke = 1.2f, gap = 2.6f;
        Primitive(PrimitiveType.Cube, "Backing", placeholder, backing, new Vector3(0f, 0f, 0.6f), Vector3.zero,
            new Vector3(3f * charWidth + 2f * gap + 6f, charHeight + 5f, 0.6f));
        Primitive(PrimitiveType.Quad, "Glow", placeholder, glow, new Vector3(0f, 0f, -0.2f), Vector3.zero, new Vector3(70f, 42f, 1f));

        // The tube texture is soft across its v axis, so quads are twice the stroke to give the
        // falloff room; vertical strokes are the same quad turned 90 degrees.
        void Tube(string name, Vector3 position, bool vertical, float length, float width)
        {
            var euler = new Vector3(0f, 0f, vertical ? 90f : 0f);
            Primitive(PrimitiveType.Quad, name, placeholder, tube, position, euler, new Vector3(length, width * 2f, 1f));
            Primitive(PrimitiveType.Quad, name + "_Halo", placeholder, halo, position + new Vector3(0f, 0f, 0.1f), euler,
                new Vector3(length + width * 3f, width * 7f, 1f));
        }

        // Segments: a top, b top-right, c bottom-right, d bottom, e bottom-left, f top-left, g middle.
        var glyphs = new[] { ("2", "abged"), ("4", "fgbc"), ("H", "febcg") };
        for (var c = 0; c < glyphs.Length; c++)
        {
            var origin = new Vector3((c - 1) * (charWidth + gap), 0f, -0.5f);
            foreach (var segment in glyphs[c].Item2)
            {
                var (offset, vertical) = segment switch
                {
                    'a' => (new Vector2(0f, charHeight * 0.5f), false),
                    'b' => (new Vector2(charWidth * 0.5f, charHeight * 0.25f), true),
                    'c' => (new Vector2(charWidth * 0.5f, -charHeight * 0.25f), true),
                    'd' => (new Vector2(0f, -charHeight * 0.5f), false),
                    'e' => (new Vector2(-charWidth * 0.5f, -charHeight * 0.25f), true),
                    'f' => (new Vector2(-charWidth * 0.5f, charHeight * 0.25f), true),
                    _ => (Vector2.zero, false),
                };
                var length = vertical ? charHeight * 0.5f - stroke * 0.3f : charWidth - stroke * 0.3f;
                Tube($"Tube_{glyphs[c].Item1}_{segment}", origin + (Vector3)offset, vertical, length, stroke);
            }
        }

        // Thin border tube around the letters.
        var bw = 3f * charWidth + 2f * gap + 4f;
        var bh = charHeight + 3.6f;
        Tube("Border_Top", new Vector3(0f, bh * 0.5f, -0.5f), false, bw, 0.6f);
        Tube("Border_Bottom", new Vector3(0f, -bh * 0.5f, -0.5f), false, bw, 0.6f);
        Tube("Border_Left", new Vector3(-bw * 0.5f, 0f, -0.5f), true, bh, 0.6f);
        Tube("Border_Right", new Vector3(bw * 0.5f, 0f, -0.5f), true, bh, 0.6f);
        return slot;
    }

    struct CarLook
    {
        public Material Body, Trim, Glass, Headlight, TailLight;
    }

    static void Car(Transform parent, string name, float laneSy, float depth, bool leftToRight, float firstDelay,
        CarLook look, Material glowMaterial, Material trailMaterial, string headHex, string tailHex)
    {
        var lane = ScreenToWorld(0.5f, laneSy, depth);
        // Start and end just past the frame edges (plus the trail) so cars never pop in or out.
        var reach = ScreenWidth(0.5f, depth) + 0.06f * depth;
        var startX = leftToRight ? -reach : reach;
        var slot = ModelSlot(name, parent, new Vector3(startX, lane.y, depth));

        // Hover car: the slot is the rear of the car (where the trail starts), the nose points the
        // way it flies, turned a little towards the camera so a sliver of the front shows.
        var model = Instance(slot, CarModel, "Model");
        model.transform.localScale = Vector3.one * CarScale;
        var noseAlongX = MeshOf(model).bounds.center.x > 0f;
        var yaw = (noseAlongX == leftToRight ? 0f : 180f) + (leftToRight ? 10f : -10f);
        model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            var materials = r.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                materials[i] = (materials[i] != null ? materials[i].name : "") switch
                {
                    "Headlights" => look.Headlight,
                    "TailLights" => look.TailLight,
                    "Windows" => look.Glass,
                    "Grey" => look.Trim,
                    _ => look.Body,
                };
            }
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // Soft flare on the lights we see: headlights at the nose (left to right), tail lights at
        // the rear (right to left); both end up on the car's +X end.
        var bounds = model.GetComponentInChildren<Renderer>().bounds;
        var lightPoint = new Vector3(bounds.max.x - 0.4f, bounds.center.y, bounds.min.z) - slot.position;
        Primitive(PrimitiveType.Quad, "LightGlow", slot, glowMaterial, lightPoint, Vector3.zero, Vector3.one * (0.012f * depth));

        var trail = slot.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = trailMaterial;
        trail.time = 0.9f;
        trail.minVertexDistance = 0.004f * depth;
        trail.widthMultiplier = 0.006f * depth;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Hex(headHex), 0f), new GradientColorKey(Hex(tailHex), 1f) },
            new[] { new GradientAlphaKey(0.8f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;

        // Same on-screen crossing time (~9-12 s) at every depth: speed scales with distance.
        var mover = slot.gameObject.AddComponent<CityFlyingCar>();
        Set(mover, "trail", trail);
        Set(mover, "startX", startX);
        Set(mover, "endX", -startX);
        Set(mover, "heightRange", new Vector2(lane.y - 0.012f * depth, lane.y + 0.012f * depth));
        Set(mover, "speedRange", new Vector2(0.11f * depth, 0.15f * depth));
        Set(mover, "intervalRange", new Vector2(4f, 11f));
        Set(mover, "firstDelay", firstDelay);
        Set(mover, "bobAmplitude", 0.002f * depth);
    }

    // Window frame: simple dark boxes built here (no downloaded model would read better as a
    // near-black silhouette at 3 m), with a faint city-lit lip on the inner edges.
    static void BuildWindowFrame(Transform parent, Material frame, Material edge)
    {
        var model = Group("Model", ModelSlot("WindowFrame", parent));
        var width = ScreenWidth(1.2f, FrameDepth);

        // Top band: down to 6.5% of the frame, with a faint lit lip on its lower edge.
        var bandTop = ScreenToWorld(0.5f, -0.2f, FrameDepth).y;
        var bandBottom = ScreenToWorld(0.5f, 0.065f, FrameDepth).y;
        Primitive(PrimitiveType.Cube, "TopBand", model, frame,
            new Vector3(0f, (bandTop + bandBottom) * 0.5f, FrameDepth + 0.02f), Vector3.zero, new Vector3(width, bandTop - bandBottom, 0.04f));
        var lip = ScreenWidth(0.004f, FrameDepth);
        Primitive(PrimitiveType.Quad, "TopBand_Edge", model, edge,
            new Vector3(0f, bandBottom + lip * 0.5f, FrameDepth - 0.01f), Vector3.zero, new Vector3(width, lip, 1f));

        // Mullions just outside the shoulders (0.33..0.67), so the person sits in the middle pane.
        var sillY = ScreenToWorld(0.5f, 0.865f, FrameDepth).y;
        foreach (var (name, sx, inward) in new[] { ("Mullion_Left", 0.265f, 1f), ("Mullion_Right", 0.735f, -1f) })
        {
            var x = ScreenToWorld(sx, 0.5f, FrameDepth).x;
            var w = ScreenWidth(0.026f, FrameDepth);
            Primitive(PrimitiveType.Cube, name, model, frame,
                new Vector3(x, (bandBottom + sillY) * 0.5f, FrameDepth + 0.02f), Vector3.zero, new Vector3(w, bandBottom - sillY, 0.04f));
            // City light catching the inner edge.
            Primitive(PrimitiveType.Quad, name + "_Edge", model, edge,
                new Vector3(x + inward * (w - lip) * 0.5f, (bandBottom + sillY) * 0.5f, FrameDepth - 0.01f), Vector3.zero,
                new Vector3(lip, bandBottom - sillY, 1f));
        }
    }

    // Glossy smoked-walnut sill (Poly Haven texture on a board): the neon's pink spill and the
    // room fill light show on it.
    static void BuildSill(Transform parent, Material walnut)
    {
        var model = Group("Model", ModelSlot("Sill", parent));
        // Below eye level, so we look down on its top; its far edge meets the glass at 86.5%.
        var y = ScreenToWorld(0.5f, 0.865f, FrameDepth).y;
        const float near = 0.8f;
        var length = FrameDepth - near;
        var width = ScreenWidth(1.2f, FrameDepth);
        var board = Primitive(PrimitiveType.Cube, "Board", model, walnut,
            new Vector3(0f, y - 0.03f, near + length * 0.5f), Vector3.zero, new Vector3(width, 0.06f, length));
        board.GetComponent<Renderer>().receiveShadows = true; // the plants' shadows land here
    }

    // Soft pink smear on the sill under the sign: from this angle the glossy sill can't show the
    // sign's mirror image, so this stands in for it. Flickers with the sign.
    static Renderer BuildNeonReflection(Transform parent, Material material)
    {
        var y = ScreenToWorld(0.5f, 0.865f, FrameDepth).y + 0.004f;
        var spot = ScreenToWorld(0.865f, 0.5f, FrameDepth - 0.35f);
        var slot = ModelSlot("SillNeonReflection", parent, new Vector3(spot.x, y, spot.z));
        return Primitive(PrimitiveType.Quad, "Smear", slot, material, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.6f, 1.1f, 1f))
            .GetComponent<Renderer>();
    }

    // A potted plant standing on the sill at a screen x and depth.
    static void Plant(Transform parent, string name, string modelPath, float sx, float depth, float scale, float yaw,
        (string source, Material material)[] materials)
    {
        var sillY = ScreenToWorld(0.5f, 0.865f, FrameDepth).y;
        var slot = ModelSlot(name, parent, new Vector3(ScreenToWorld(sx, 0.5f, depth).x, sillY, depth));
        var model = Instance(slot, modelPath, "Model");
        model.transform.localScale = Vector3.one * scale;
        model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            var shared = r.sharedMaterials;
            for (var i = 0; i < shared.Length; i++)
                foreach (var (source, material) in materials)
                    if (shared[i] != null && shared[i].name == source) shared[i] = material;
            r.sharedMaterials = shared;
            r.shadowCastingMode = ShadowCastingMode.On; // grounds the plant on the sill
            r.receiveShadows = false;
        }
    }

    // ---------- assets ----------

    static GameObject Instance(Transform parent, string path, string name)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new FileNotFoundException(path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        go.name = name;
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go;
    }

    static Mesh MeshOf(GameObject go) => go.GetComponentInChildren<MeshFilter>().sharedMesh;

    static void Assign(Renderer renderer, Material material)
    {
        var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
        for (var i = 0; i < materials.Length; i++) materials[i] = material;
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    // Where a ray meets a model's mesh (a temporary collider; nothing stays in the scene).
    static Vector3 RayHit(Renderer renderer, Ray ray)
    {
        var collider = renderer.gameObject.AddComponent<MeshCollider>();
        collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Physics.SyncTransforms();
        var hit = collider.Raycast(ray, out var info, 5000f);
        Object.DestroyImmediate(collider);
        if (!hit) throw new System.InvalidOperationException($"Ray missed {renderer.name}");
        return info.point;
    }

    // Model import: no cameras/lights/animation; buildings and the mast take no materials (the
    // builder assigns its own); the car and plants keep theirs by name, for the builder to remap.
    static void ConfigureModel(string path, bool namedMaterials)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
        var mode = namedMaterials ? ModelImporterMaterialImportMode.ImportViaMaterialDescription : ModelImporterMaterialImportMode.None;
        if (importer.materialImportMode == mode && !importer.importAnimation && !importer.importCameras && !importer.importLights
            && importer.animationType == ModelImporterAnimationType.None && !importer.generateSecondaryUV) return;
        importer.materialImportMode = mode;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.generateSecondaryUV = false; // UV1 holds the facade data
        importer.SaveAndReimport();
    }

    static Texture2D Tex(string path, bool normalMap = false)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path) ?? throw new FileNotFoundException(path);
        var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != type || importer.maxTextureSize != 1024)
        {
            importer.textureType = type;
            importer.maxTextureSize = 1024;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------- materials ----------

    static Material TexturedLit(string path, string albedo, string normal, Color tint, float smoothness, Vector2 tiling,
        bool bothFaces = false)
    {
        var material = LitMaterial(path, tint, smoothness, 0f, default, 0f, Tex(albedo));
        material.SetTexture("_BumpMap", Tex(normal, true));
        material.EnableKeyword("_NORMALMAP");
        material.SetTextureScale("_BaseMap", tiling);
        material.SetFloat("_Cull", bothFaces ? 0f : 2f);
        material.doubleSidedGI = bothFaces;
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material RimMaterial(string path, string body, string shade, Color rim, Vector4 direction, float power)
    {
        var material = ShaderMaterial(path, RimShader);
        material.SetColor("_BaseColor", Hex(body));
        material.SetColor("_ShadeColor", Hex(shade));
        material.SetColor("_RimColor", rim);
        material.SetVector("_RimDirection", direction);
        material.SetFloat("_RimPower", power);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void NoSkyReflections(Material material)
    {
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(material);
    }

    static Material BuildingMaterial(string path, string wall, string windowOff, float warm, float cool, Vector2 cell,
        Vector2 window, float margin, float lit, float coolFraction, float dynamic, string fog, float fogTop, float fogBottom, float fogMax)
    {
        var material = ShaderMaterial(path, WindowShader);
        material.SetColor("_WallColor", Hex(wall));
        material.SetColor("_WindowOffColor", Hex(windowOff));
        material.SetColor("_WarmColor", Hdr("#ffcf7a", warm));
        material.SetColor("_CoolColor", Hdr("#79e8ff", cool));
        material.SetVector("_CellSize", cell);
        material.SetVector("_WindowSize", window);
        material.SetFloat("_Margin", margin);
        material.SetFloat("_LitFraction", lit);
        material.SetFloat("_CoolFraction", coolFraction);
        material.SetFloat("_DynamicFraction", dynamic);
        material.SetColor("_FogColor", Hex(fog));
        material.SetFloat("_FogTop", fogTop);
        material.SetFloat("_FogBottom", fogBottom);
        material.SetFloat("_FogMax", fogMax);
        EditorUtility.SetDirty(material);
        return material;
    }

    // [HDR] color properties (AdditiveUnlit's _BaseColor, the window colors, _EmissionColor) are
    // used as linear values as they are, without the sRGB conversion plain colors get; converting
    // the design's hex here keeps hues true (otherwise the neon comes out lavender). Alpha stays 1.
    static Color Hdr(string hex, float intensity)
    {
        var c = Hex(hex).linear;
        return new Color(c.r * intensity, c.g * intensity, c.b * intensity, 1f);
    }

    // White line, soft across v (gaussian) and slightly at its ends: neon tubes and car trails.
    static Color SoftLinePixel(float u, float v)
    {
        var across = Mathf.Exp(-Mathf.Pow(v - 0.5f, 2f) / (2f * 0.16f * 0.16f));
        var ends = Mathf.SmoothStep(0f, 1f, u / 0.06f) * Mathf.SmoothStep(0f, 1f, (1f - u) / 0.06f);
        return new Color(1f, 1f, 1f, across * ends);
    }

    // The kit's Set doesn't take arrays.
    static void SetArray(Object target, string field, params Object[] values)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        p.arraySize = values.Length;
        for (var i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
