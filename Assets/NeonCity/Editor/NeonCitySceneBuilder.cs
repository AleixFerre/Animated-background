using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static BackgroundSceneKit;

// Builds Assets/Scenes/NeonCity.unity: a night skyline seen from a high apartment window.
// Two rows of buildings with procedural windows, flying cars with light trails, a flickering
// "24H" neon sign and the dark interior window frame in front. Everything visible is a
// primitive placeholder inside a slot (see Assets/NeonCity/README.md); run again to rebuild.
public static class NeonCitySceneBuilder
{
    const string Root = "Assets/NeonCity";
    const string Materials = Root + "/Placeholders/Materials";
    const string Textures = Root + "/Placeholders/Textures";
    const string ScenePath = "Assets/Scenes/NeonCity.unity";
    const string WindowShader = "NeonCity/BuildingWindows";

    // The camera sits at the origin looking down +Z and never moves: the person's webcam is
    // still, so the room (window frame) must stay still around them too.
    const float FieldOfView = 40f;
    const float FrameDepth = 3.25f;
    const float SignDepth = 183.5f; // just in front of the sign tower's face (z 185)

    static readonly Color NeonPink = Hex("#ff5fd9");

    [MenuItem("Tools/Animated Background/Build Neon City Scene")]
    public static void Build()
    {
        if (!NewScene(out var scene)) return;

        // ---------- placeholder textures and materials ----------
        // Sky quad: v 0.09..0.91 is on screen; the pink glow peaks just under the middle.
        var skyTexture = SaveTexture(Textures + "/PH_SkyGradient.png", VerticalGradient(4, 512,
            (0.00f, "#5e2158"), (0.40f, "#7a2a66"), (0.55f, "#3d1658"), (0.85f, "#120725"), (1.00f, "#120725")), mipmaps: false);
        var dotTexture = SaveTexture(Textures + "/PH_SoftDot.png", SoftDot(64));
        var lineTexture = SaveTexture(Textures + "/PH_SoftLine.png", Procedural(64, 16, SoftLinePixel));
        // Sill top seen at a grazing angle: v = 1 is the far edge against the glass.
        var sillTexture = SaveTexture(Textures + "/PH_SillTop.png", VerticalGradient(4, 256,
            (0.00f, "#07040d"), (0.80f, "#0d0818"), (0.955f, "#120b21"), (0.97f, "#2a1d45"), (1.00f, "#2a1d45")), mipmaps: false);

        var skyMaterial = UnlitMaterial(Materials + "/PH_Sky.mat", Color.white, skyTexture);
        var farMaterial = BuildingMaterial(Materials + "/PH_BuildingsFar.mat", "#2a1543", "#2f1a4a",
            warm: 0.45f, cool: 0.45f, cell: new Vector2(3.5f, 5f), window: new Vector2(0.45f, 0.4f),
            lit: 0.14f, coolFraction: 0.12f, dynamic: 0.02f, fog: "#7a2a66", fogTop: 16f, fogBottom: -65f, fogMax: 0.8f);
        var nearMaterial = BuildingMaterial(Materials + "/PH_BuildingsNear.mat", "#170b2a", "#21123a",
            warm: 0.95f, cool: 0.9f, cell: new Vector2(4f, 5.5f), window: new Vector2(0.5f, 0.45f),
            lit: 0.33f, coolFraction: 0.18f, dynamic: 0.04f, fog: "#4a1a5e", fogTop: -16f, fogBottom: -60f, fogMax: 0.5f);

        var tubeMaterial = AdditiveMaterial(Materials + "/PH_NeonTube.mat", lineTexture, Hdr("#ff5fd9", 1.2f));
        // Wide, faint copy of every tube: a hand-made halo that keeps the sign's pink (bloom on a
        // clipped core drifts to magenta).
        var haloMaterial = AdditiveMaterial(Materials + "/PH_NeonHalo.mat", lineTexture, Hdr("#ff5fd9", 0.3f));
        var glowMaterial = AdditiveMaterial(Materials + "/PH_NeonGlow.mat", dotTexture, Hdr("#ff5fd9", 0.6f));
        var backingMaterial = UnlitMaterial(Materials + "/PH_NeonBacking.mat", Hex("#12081c"));
        var reflectionMaterial = AdditiveMaterial(Materials + "/PH_NeonReflection.mat", dotTexture, Hdr("#ff5fd9", 0.45f));

        var warmHead = AdditiveMaterial(Materials + "/PH_CarHeadWarm.mat", dotTexture, Hdr("#ffe9a8", 4f));
        var pinkHead = AdditiveMaterial(Materials + "/PH_CarHeadPink.mat", dotTexture, Hdr("#ff8aa3", 4f));
        var warmTrail = AdditiveMaterial(Materials + "/PH_CarTrailWarm.mat", lineTexture, Hdr("#ffe9a8", 1.6f));
        var pinkTrail = AdditiveMaterial(Materials + "/PH_CarTrailPink.mat", lineTexture, Hdr("#ff8aa3", 1.6f));

        var frameMaterial = UnlitMaterial(Materials + "/PH_WindowFrame.mat", Hex("#0a0612"));
        var frameEdgeMaterial = UnlitMaterial(Materials + "/PH_WindowFrameEdge.mat", Hex("#1d1433"));
        var sillBodyMaterial = UnlitMaterial(Materials + "/PH_SillBody.mat", Hex("#0d0818"));
        var sillTopMaterial = UnlitMaterial(Materials + "/PH_SillTop.mat", Color.white, sillTexture);

        // Stronger bloom than the other scenes: the neon and the car lights carry the mood.
        // Threshold 1 keeps the (sub-1) windows crisp and only blooms the HDR lights.
        // DefaultPost also turns off the pipeline's tonemapping and motion blur.
        var profile = VolumeProfileAsset(Root + "/Settings/NeonCityVolume.asset", p => DefaultPost(p, 1f, 1.6f, 0.3f));

        // ---------- rendering ----------
        var rendering = Group("Rendering");
        rendering.gameObject.AddComponent<FrameRateCap>();
        SpoutCamera(rendering, Vector3.zero, Vector3.zero, FieldOfView, Hex("#120725"));
        GlobalVolume(rendering, profile);
        // Placeholders are unlit; these lights are for the real (lit) frame and building meshes:
        // a dim purple city glow from outside and the neon's pink spill on the sill.
        DirectionalLight(rendering, "CityGlow", Hex("#7a2a66"), 0.3f, new Vector3(10f, 180f, 0f));
        var spill = PointLight(rendering, "NeonSpill", ScreenToWorld(0.86f, 0.55f, 3.8f), NeonPink, 1.5f, 3f);

        // ---------- sky ----------
        var sky = Group("Sky");
        Slot("SkyBackdrop", sky, out var skyPlaceholder, new Vector3(0f, 0f, 900f));
        Primitive(PrimitiveType.Quad, "Gradient", skyPlaceholder, skyMaterial, Vector3.zero, Vector3.zero, new Vector3(1400f, 800f, 1f));

        // ---------- city ----------
        var city = Group("City");
        BuildFarBuildings(city, farMaterial);
        BuildNearBuildings(city, nearMaterial);
        var sign = BuildNeonSign(city, tubeMaterial, haloMaterial, glowMaterial, backingMaterial);

        // ---------- traffic ----------
        var traffic = Group("Traffic");
        // (screen y of the lane, depth, left-to-right?, first delay). Warm headlights fly
        // left to right, red-pink tail lights right to left. Far lanes pass behind the near
        // buildings; all lanes stay above the person's head.
        Car(traffic, "FlyingCar_01", 0.22f, 150f, true, 1f, warmHead, warmTrail, "#ffe9a8", "#ffb36b");
        Car(traffic, "FlyingCar_02", 0.31f, 175f, false, 4f, pinkHead, pinkTrail, "#ff8aa3", "#ff4f7a");
        Car(traffic, "FlyingCar_03", 0.38f, 320f, true, 7f, warmHead, warmTrail, "#ffe9a8", "#ffb36b");
        Car(traffic, "FlyingCar_04", 0.14f, 300f, false, 9.5f, pinkHead, pinkTrail, "#ff8aa3", "#ff4f7a");
        Car(traffic, "FlyingCar_05", 0.27f, 380f, false, 13f, pinkHead, pinkTrail, "#ff8aa3", "#ff4f7a");

        // ---------- interior ----------
        var interior = Group("Interior");
        BuildWindowFrame(interior, frameMaterial, frameEdgeMaterial);
        BuildSill(interior, sillBodyMaterial, sillTopMaterial);
        var reflection = BuildNeonReflection(interior, reflectionMaterial);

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

    // A box from `bottom` up to a top edge given in screen y, centered at screen x.
    static void Tower(Transform parent, string name, Material material, float sx, float widthFraction, float topSy,
        float depth, float bottom, float thickness)
    {
        var top = ScreenToWorld(sx, topSy, depth);
        var width = ScreenWidth(widthFraction, depth);
        Primitive(PrimitiveType.Cube, name, parent, material,
            new Vector3(top.x, (top.y + bottom) * 0.5f, depth + thickness * 0.5f), Vector3.zero,
            new Vector3(width, top.y - bottom, thickness));
    }

    static void BuildFarBuildings(Transform parent, Material material)
    {
        Slot("Buildings_Far", parent, out var placeholder);
        // Tall and many, but lower in the middle so the sky stays open above the head.
        var random = new System.Random(24);
        float Next(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        var x = -340f;
        for (var i = 0; x < 340f; i++)
        {
            var width = Next(14f, 32f);
            var depth = Next(430f, 480f);
            var center = x + width * 0.5f;
            var calm = Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 150f, Mathf.Abs(center))));
            var top = Next(25f, 125f) * calm;
            Primitive(PrimitiveType.Cube, $"Tower_{i:00}", placeholder, material,
                new Vector3(center, (top - 260f) * 0.5f, depth + 10f), Vector3.zero, new Vector3(width, top + 260f, 20f));
            x += width + Next(-4f, 5f);
        }
    }

    static void BuildNearBuildings(Transform parent, Material material)
    {
        Slot("Buildings_Near", parent, out var placeholder);
        // (screen x, screen width, top in screen y, depth). Tall at the sides, low in the
        // middle behind the person; the tall one at x 0.86 carries the neon sign.
        var towers = new[]
        {
            new Vector4(0.04f, 0.10f, 0.10f, 215f), new Vector4(0.13f, 0.09f, 0.27f, 240f),
            new Vector4(0.21f, 0.08f, 0.17f, 205f), new Vector4(0.31f, 0.10f, 0.40f, 250f),
            new Vector4(0.42f, 0.09f, 0.50f, 265f), new Vector4(0.53f, 0.10f, 0.55f, 255f),
            new Vector4(0.63f, 0.08f, 0.43f, 245f), new Vector4(0.71f, 0.08f, 0.29f, 225f),
            new Vector4(0.86f, 0.15f, 0.07f, 200f), new Vector4(0.98f, 0.08f, 0.21f, 230f),
        };
        for (var i = 0; i < towers.Length; i++)
        {
            var t = towers[i];
            Tower(placeholder, $"Tower_{i:00}", material, t.x, t.y, t.z, t.w - 15f, -200f, 30f);
        }
        // A few roof crowns so the silhouette isn't all flat tops.
        Tower(placeholder, "Crown_00", material, 0.04f, 0.05f, 0.07f, 207f, 0f, 14f);
        Tower(placeholder, "Crown_02", material, 0.21f, 0.035f, 0.13f, 197f, 0f, 14f);
        Tower(placeholder, "Crown_08", material, 0.86f, 0.08f, 0.04f, 192f, 0f, 14f);
        Tower(placeholder, "Antenna_08", material, 0.875f, 0.003f, -0.02f, 192f, 0f, 1f);
    }

    // "24H" in seven-segment strokes of soft additive quads, on a dark backing panel, framed by
    // a thinner tube, with a wide soft glow washing the wall. CityNeonFlicker goes on the slot.
    static Transform BuildNeonSign(Transform parent, Material tube, Material halo, Material glow, Material backing)
    {
        var center = ScreenToWorld(0.865f, 0.30f, SignDepth);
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

    static void Car(Transform parent, string name, float laneSy, float depth, bool leftToRight, float firstDelay,
        Material headMaterial, Material trailMaterial, string headHex, string tailHex)
    {
        var lane = ScreenToWorld(0.5f, laneSy, depth);
        // Start and end just past the frame edges (plus the trail) so cars never pop in or out.
        var reach = ScreenWidth(0.5f, depth) + 0.06f * depth;
        var startX = leftToRight ? -reach : reach;
        var slot = Slot(name, parent, out var placeholder, new Vector3(startX, lane.y, depth));

        Primitive(PrimitiveType.Quad, "Head", placeholder, headMaterial, Vector3.zero, Vector3.zero, Vector3.one * (0.02f * depth));

        var trail = slot.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = trailMaterial;
        trail.time = 0.9f;
        trail.minVertexDistance = 0.004f * depth;
        trail.widthMultiplier = 0.007f * depth;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.25f));
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Hex(headHex), 0f), new GradientColorKey(Hex(tailHex), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.emitting = false;

        // Same on-screen crossing time (~9-12 s) at every depth: speed scales with distance.
        var car = slot.gameObject.AddComponent<CityFlyingCar>();
        Set(car, "trail", trail);
        Set(car, "startX", startX);
        Set(car, "endX", -startX);
        Set(car, "heightRange", new Vector2(lane.y - 0.012f * depth, lane.y + 0.012f * depth));
        Set(car, "speedRange", new Vector2(0.11f * depth, 0.15f * depth));
        Set(car, "intervalRange", new Vector2(4f, 11f));
        Set(car, "firstDelay", firstDelay);
        Set(car, "bobAmplitude", 0.002f * depth);
    }

    static void BuildWindowFrame(Transform parent, Material frame, Material edge)
    {
        Slot("WindowFrame", parent, out var placeholder);
        var width = ScreenWidth(1.2f, FrameDepth);

        // Top band: down to 6.5% of the frame, with a faint lit lip on its lower edge.
        var bandTop = ScreenToWorld(0.5f, -0.2f, FrameDepth).y;
        var bandBottom = ScreenToWorld(0.5f, 0.065f, FrameDepth).y;
        Primitive(PrimitiveType.Cube, "TopBand", placeholder, frame,
            new Vector3(0f, (bandTop + bandBottom) * 0.5f, FrameDepth + 0.02f), Vector3.zero, new Vector3(width, bandTop - bandBottom, 0.04f));
        var lip = ScreenWidth(0.004f, FrameDepth);
        Primitive(PrimitiveType.Quad, "TopBand_Edge", placeholder, edge,
            new Vector3(0f, bandBottom + lip * 0.5f, FrameDepth - 0.01f), Vector3.zero, new Vector3(width, lip, 1f));

        // Mullions just outside the shoulders (0.33..0.67), so the person sits in the middle pane.
        var sillY = ScreenToWorld(0.5f, 0.865f, FrameDepth).y;
        foreach (var (name, sx, inward) in new[] { ("Mullion_Left", 0.265f, 1f), ("Mullion_Right", 0.735f, -1f) })
        {
            var x = ScreenToWorld(sx, 0.5f, FrameDepth).x;
            var w = ScreenWidth(0.026f, FrameDepth);
            Primitive(PrimitiveType.Cube, name, placeholder, frame,
                new Vector3(x, (bandBottom + sillY) * 0.5f, FrameDepth + 0.02f), Vector3.zero, new Vector3(w, bandBottom - sillY, 0.04f));
            // City light catching the inner edge.
            Primitive(PrimitiveType.Quad, name + "_Edge", placeholder, edge,
                new Vector3(x + inward * (w - lip) * 0.5f, (bandBottom + sillY) * 0.5f, FrameDepth - 0.01f), Vector3.zero,
                new Vector3(lip, bandBottom - sillY, 1f));
        }
    }

    static void BuildSill(Transform parent, Material body, Material top)
    {
        Slot("Sill", parent, out var placeholder);
        // Below eye level, so we look down on its top; its far edge meets the glass at 86.5%.
        var y = ScreenToWorld(0.5f, 0.865f, FrameDepth).y;
        const float near = 0.8f;
        var length = FrameDepth - near;
        var width = ScreenWidth(1.2f, FrameDepth);
        Primitive(PrimitiveType.Cube, "Body", placeholder, body,
            new Vector3(0f, y - 0.15f, near + length * 0.5f), Vector3.zero, new Vector3(width, 0.3f, length));
        Primitive(PrimitiveType.Quad, "Top", placeholder, top,
            new Vector3(0f, y + 0.002f, near + length * 0.5f), new Vector3(90f, 0f, 0f), new Vector3(width, length, 1f));
    }

    // Pink smear on the sill under the sign. Goes away once the real sill is a glossy Lit
    // material lit by Rendering/NeonSpill.
    static Renderer BuildNeonReflection(Transform parent, Material material)
    {
        var y = ScreenToWorld(0.5f, 0.865f, FrameDepth).y + 0.004f;
        var spot = ScreenToWorld(0.865f, 0.5f, FrameDepth - 0.35f);
        Slot("SillNeonReflection", parent, out var placeholder, new Vector3(spot.x, y, spot.z));
        return Primitive(PrimitiveType.Quad, "Smear", placeholder, material, Vector3.zero, new Vector3(90f, 0f, 0f), new Vector3(0.6f, 1.1f, 1f))
            .GetComponent<Renderer>();
    }

    // ---------- materials ----------

    static Material BuildingMaterial(string path, string wall, string windowOff, float warm, float cool, Vector2 cell,
        Vector2 window, float lit, float coolFraction, float dynamic, string fog, float fogTop, float fogBottom, float fogMax)
    {
        var material = ShaderMaterial(path, WindowShader);
        material.SetColor("_WallColor", Hex(wall));
        material.SetColor("_WindowOffColor", Hex(windowOff));
        material.SetColor("_WarmColor", Hdr("#ffcf7a", warm));
        material.SetColor("_CoolColor", Hdr("#79e8ff", cool));
        material.SetVector("_CellSize", cell);
        material.SetVector("_WindowSize", window);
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

    // [HDR] color properties (AdditiveUnlit's _BaseColor, the window colors) are used as
    // linear values as they are, without the sRGB conversion plain colors get; converting the
    // design's hex here keeps hues true (otherwise the neon comes out lavender). Alpha stays 1.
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
