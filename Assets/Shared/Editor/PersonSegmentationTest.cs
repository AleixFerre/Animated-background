using System;
using System.Diagnostics;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

// Prueba numérica del recorte, sin la cámara real: pone la persona de prueba (Resources/TestPerson.png,
// con su alfa sacado del verde) delante de varios fondos, la pasa por el mismo camino que la webcam
// (PersonSegmenter y el pase de afinado de PersonComposite.shader) y compara el recorte con el alfa
// conocido. Solo da números (no guarda ni enseña ninguna imagen), en la consola (y el log):
//   IoU        intersección / unión de las zonas con alfa > 0,5
//   MAE        error absoluto medio del alfa en toda la imagen
//   borde MAE  lo mismo en una franja de ±5 píxeles alrededor del contorno
//   parpadeo   cambio medio del alfa entre fotogramas seguidos en esa franja, con ruido de sensor
// Desde el menú o en batchmode (sin -nographics, hace falta la GPU):
//   Unity -batchmode -quit -projectPath . -executeMethod PersonSegmentationTest.Run -logFile log.txt
public static class PersonSegmentationTest
{
    const int W = 1280, H = 720, Band = 5, FlickerFrames = 30, TimingRuns = 200;
    const int PassFeedTestPerson = 4;
    static readonly string[] Backdrops =
    {
        null, // la pared lisa de la persona de prueba del programa
        "Thumbnails/AuroraLake", "Thumbnails/CozyRoom", "Thumbnails/FireflyForest",
        "Thumbnails/FloatingIslands", "Thumbnails/NeonCity", "Thumbnails/Underwater",
    };
    static readonly string[] AssetBackdrops =
    {
        "Assets/CozyRoom/Art/Surfaces/wall_plaster_albedo_2k.jpg",
        "Assets/CozyRoom/Art/Surfaces/wood_floor_diff_1k.jpg",
        "Assets/CozyRoom/Art/Surfaces/rough_linen_gray_1k.jpg",
        "Assets/FireflyForest/Art/Textures/forest_leaves_04_diff_1k.jpg",
    };

    [MenuItem("Tools/Animated Background/Prueba numérica del recorte")]
    public static void Run()
    {
        void Line(string text) => Debug.Log("PersonSegmentationTest: " + text);

        var material = new Material(Resources.Load<Shader>("PersonComposite")) { hideFlags = HideFlags.DontSave };
        material.SetFloat("_CamGamma", 1f);
        var person = Resources.Load<Texture2D>("TestPerson");
        var segmenter = PersonSegmenter.Create(material);
        if (person == null || segmenter == null) { Debug.LogError("PersonSegmentationTest: falta la persona de prueba o la red."); return; }
        Line($"GPU {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), compute {SystemInfo.supportsComputeShaders}");

        var frame = NewRT(RenderTextureFormat.ARGB32);
        var matte = NewRT(RenderTextureFormat.R8);
        var plain = NewRT(RenderTextureFormat.R8);
        float[] truth = GroundTruth(person);
        bool[] band = EdgeBand(truth);
        material.SetVector("_MaskSize", new Vector4(PersonSegmenter.Width, PersonSegmenter.Height, 1f / PersonSegmenter.Width, 1f / PersonSegmenter.Height));
        material.SetVector("_Refine", PersonCompositor.RefineParams);
        Line($"persona {Fraction(truth):P1} de la imagen, franja del borde {Count(band)} px");

        double[] sumRefined = new double[3], sumPlain = new double[3];
        int n = 0;
        var backdrops = new System.Collections.Generic.List<(string name, Texture texture)>();
        foreach (var name in Backdrops) backdrops.Add((name ?? "pared", name == null ? null : Resources.Load<Texture2D>(name)));
        foreach (var path in AssetBackdrops) backdrops.Add((Path.GetFileNameWithoutExtension(path), AssetDatabase.LoadAssetAtPath<Texture2D>(path)));
        foreach (var (name, backdrop) in backdrops)
        {
            Feed(material, person, frame, backdrop, 0f, 0);
            segmenter.ResetHistory();
            segmenter.Run(frame);
            Refine(material, segmenter, frame, matte, plain);
            var r = Score(Read(matte), truth, band);
            var p = Score(Read(plain), truth, band);
            for (int i = 0; i < 3; i++) { sumRefined[i] += r[i]; sumPlain[i] += p[i]; }
            n++;
            Line($"{name,-28} afinado IoU {r[0]:F4} MAE {r[1]:F4} borde {r[2]:F4} | solo la red (bilineal) IoU {p[0]:F4} MAE {p[1]:F4} borde {p[2]:F4}");
        }
        Line($"MEDIA ({n} fondos)  afinado IoU {sumRefined[0] / n:F4} MAE {sumRefined[1] / n:F4} borde {sumRefined[2] / n:F4} | " +
             $"solo la red IoU {sumPlain[0] / n:F4} MAE {sumPlain[1] / n:F4} borde {sumPlain[2] / n:F4}");

        // Parpadeo: la pared con ruido de sensor nuevo en cada fotograma, con y sin suavizado temporal.
        foreach (bool smooth in new[] { false, true })
        {
            segmenter.ResetHistory();
            float[] previous = null, previousMask = null;
            double change = 0, maskChange = 0, error = 0;
            for (int f = 0; f < FlickerFrames; f++)
            {
                Feed(material, person, frame, null, 0.03f, f + 1);
                if (!smooth) segmenter.ResetHistory();
                segmenter.Run(frame);
                Refine(material, segmenter, frame, matte, plain);
                var a = Read(matte);
                var m = Read(plain);
                if (previous != null) { change += MeanAbs(a, previous, band); maskChange += MeanAbs(m, previousMask, band); }
                error += Score(a, truth, band)[2];
                previous = a;
                previousMask = m;
            }
            Line($"parpadeo {(smooth ? "con" : "sin")} suavizado temporal: cambio medio por fotograma en el borde {change / (FlickerFrames - 1):F5} " +
                 $"afinado, {maskChange / (FlickerFrames - 1):F5} en la máscara de la red (borde MAE {error / FlickerFrames:F4})");
        }

        // Tiempo de pared por fotograma (red + afinado), esperando a la GPU al final: una cota alta.
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < TimingRuns; i++)
        {
            segmenter.Run(frame);
            Refine(material, segmenter, frame, matte, plain);
        }
        AsyncGPUReadback.Request(matte).WaitForCompletion();
        Line($"tiempo (Editor, reloj de pared con sincronización): {clock.Elapsed.TotalMilliseconds / TimingRuns:F3} ms por fotograma (red + afinado) en {TimingRuns} fotogramas");

        segmenter.Dispose();
        RenderTexture.active = null;
        foreach (var rt in new[] { frame, matte, plain }) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
        UnityEngine.Object.DestroyImmediate(material);
    }

    static void Feed(Material material, Texture person, RenderTexture frame, Texture backdrop, float noise, int seed)
    {
        material.SetTexture("_Backdrop", backdrop != null ? backdrop : Texture2D.blackTexture);
        // Las texturas de los fondos son sRGB: el shader las lee en lineal y las vuelve a codificar
        // como las da una webcam.
        bool srgb = backdrop != null && GraphicsFormatUtility.IsSRGBFormat(backdrop.graphicsFormat);
        material.SetVector("_TestFeed", new Vector4(backdrop != null ? 1f : 0f, noise, seed, srgb ? 1f : 0f));
        Graphics.Blit(person, frame, material, PassFeedTestPerson);
    }

    static void Refine(Material material, PersonSegmenter segmenter, RenderTexture frame, RenderTexture matte, RenderTexture plain)
    {
        material.SetTexture("_Mask", segmenter.Mask);
        material.SetTexture("_Guide", segmenter.Guide);
        Graphics.Blit(frame, matte, material, PersonCompositor.PassRefine);
        Graphics.Blit(segmenter.Mask, plain);
    }

    // El alfa de la persona de prueba, como lo saca el pase 4 del verde (a la resolución de la prueba).
    static float[] GroundTruth(Texture2D person)
    {
        var rt = NewRT(RenderTextureFormat.ARGB32);
        Graphics.Blit(person, rt);
        var request = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
        request.WaitForCompletion();
        RenderTexture.active = null;
        var data = request.GetData<Color32>();
        var alpha = new float[W * H];
        for (int i = 0; i < alpha.Length; i++)
        {
            Color32 c = data[i];
            float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
            alpha[i] = g > 0.99f && Mathf.Max(r, b) < 0.01f ? 0f : Mathf.Clamp01(1f - (g - Mathf.Max(r, b)));
        }
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
        return alpha;
    }

    static float[] Read(RenderTexture rt)
    {
        var request = AsyncGPUReadback.Request(rt, 0, TextureFormat.R8);
        request.WaitForCompletion();
        NativeArray<byte> data = request.GetData<byte>();
        var values = new float[data.Length];
        for (int i = 0; i < values.Length; i++) values[i] = data[i] / 255f;
        return values;
    }

    // IoU (alfa > 0,5), MAE y MAE en la franja del borde.
    static double[] Score(float[] a, float[] truth, bool[] band)
    {
        long inter = 0, union = 0, bandCount = 0;
        double error = 0, bandError = 0;
        for (int i = 0; i < a.Length; i++)
        {
            bool pa = a[i] > 0.5f, pt = truth[i] > 0.5f;
            if (pa && pt) inter++;
            if (pa || pt) union++;
            float e = Math.Abs(a[i] - truth[i]);
            error += e;
            if (band[i]) { bandError += e; bandCount++; }
        }
        return new[] { (double)inter / union, error / a.Length, bandError / Math.Max(1, bandCount) };
    }

    static double MeanAbs(float[] a, float[] b, bool[] band)
    {
        double sum = 0;
        long count = 0;
        for (int i = 0; i < a.Length; i++)
            if (band[i]) { sum += Math.Abs(a[i] - b[i]); count++; }
        return sum / Math.Max(1, count);
    }

    // Píxeles a menos de Band píxeles del contorno (dilatación distinta de erosión, por filas y columnas).
    static bool[] EdgeBand(float[] truth)
    {
        var inside = new bool[W * H];
        for (int i = 0; i < inside.Length; i++) inside[i] = truth[i] > 0.5f;
        bool[] any = Filter(Filter(inside, true, true), true, false), all = Filter(Filter(inside, false, true), false, false);
        var band = new bool[W * H];
        for (int i = 0; i < band.Length; i++) band[i] = any[i] != all[i];
        return band;
    }

    static bool[] Filter(bool[] source, bool dilate, bool horizontal)
    {
        var result = new bool[source.Length];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool value = !dilate;
                for (int d = -Band; d <= Band; d++)
                {
                    int sx = horizontal ? Mathf.Clamp(x + d, 0, W - 1) : x, sy = horizontal ? y : Mathf.Clamp(y + d, 0, H - 1);
                    bool s = source[sy * W + sx];
                    if (dilate ? s : !s) { value = dilate; break; }
                }
                result[y * W + x] = value;
            }
        return result;
    }

    static float Fraction(float[] alpha)
    {
        int count = 0;
        foreach (var a in alpha) if (a > 0.5f) count++;
        return (float)count / alpha.Length;
    }

    static int Count(bool[] values)
    {
        int count = 0;
        foreach (var v in values) if (v) count++;
        return count;
    }

    static RenderTexture NewRT(RenderTextureFormat format)
    {
        var rt = new RenderTexture(W, H, 0, format, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        rt.Create();
        return rt;
    }
}
