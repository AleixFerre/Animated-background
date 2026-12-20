using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

/// <summary>
/// Escena para comparar redes de recorte de persona (Assets/Scenes/CutoutLab.unity, solo en el
/// Editor; ver Assets/CutoutLab/README.md). Pasa el mismo fotograma por las cuatro redes de
/// <see cref="LabModel"/> (la actual y tres candidatas) y las enseña en una cuadrícula 2×2;
/// clic en una para verla en grande, clic otra vez para volver.
///
/// Fuente: la persona de prueba (por defecto) o una webcam elegida en la barra de arriba. La persona
/// de prueba va delante de una pared lisa o de una foto de una habitación de verdad, llena de cosas
/// (Assets/CutoutLab/Backdrops, de Tools/PersonSegmentation/make_lab_backdrops.py), y se mueve por la
/// pantalla (a un lado y a otro, más cerca y más lejos) salvo que se quite "Mover". Su recorte exacto
/// se conoce en cada fotograma, así que cada recuadro da números (IoU, error medio, error en el
/// borde y, con la persona quieta, parpadeo), como PersonSegmentationTest. Con la cámara solo se ven
/// el resultado y los milisegundos.
///
/// Mientras está abierta apaga <see cref="PersonCompositor"/> (que si no también abriría la cámara) y
/// <see cref="ControlMenu"/>.
/// </summary>
public sealed class CutoutLab : MonoBehaviour
{
    /// <summary>Qué redes se comparan.</summary>
    public enum LabSet
    {
        /// <summary>La actual y las tres candidatas (Assets/Scenes/CutoutLab.unity).</summary>
        All,
        /// <summary>RVM, MODNet mejorado y MODNet tal cual (Assets/Scenes/CutoutLabModnetRvm.unity).</summary>
        ModnetVsRvm,
    }

    public LabSet Set = LabSet.All;

    const int W = LabModel.FrameWidth, H = LabModel.FrameHeight;
    const int CameraWidth = 1920, CameraHeight = 1080, CameraFps = 30;
    const float FrameInterval = 1f / CameraFps;
    const float TestPersonNoise = 0.03f;
    const int PassFeedCamera = 3, PassFeedTestPerson = 4; // PersonComposite.shader
    const int PassTruth = 0, PassView = 1, PassMove = 4, PassBand = 5; // CutoutLab.shader
    const int Band = 5;                                     // franja del borde: ±5 píxeles
    const float MetricsInterval = 0.5f;

    static readonly string[] ViewNames = { "Escena", "Máscara", "Verde", "Ajedrez", "Error" };
    const int ViewError = 4;
    static readonly string[] BackdropNames = { "Pared", "Despacho", "Mesa", "Dormitorio", "Salón" };
    static readonly string[] BackdropFiles = { null, "Office", "OfficeDesk", "Bedroom", "LivingRoom" };

    static CutoutLab _instance;
    ImprovedModnetLabModel _improved;

    /// <summary>Sale la persona de prueba y no hay ninguna webcam abierta (para las capturas de prueba).</summary>
    public static bool ShowingTestPerson => _instance != null && _instance._camera == null;

    readonly List<LabModel> _models = new();
    Material _composite, _lab;
    Texture2D _testPerson, _sceneBackground;
    WebCamTexture _camera;
    string _cameraName;
    RenderTexture _frame, _moved, _truth, _truthBand;
    Texture2D[] _backdrops;
    bool _move = true;
    float _moveClock;
    readonly List<RenderTexture> _views = new();
    int _view, _backdrop, _solo = -1;
    float _nextFrame;
    string[] _cameras = Array.Empty<string>();

    // Medidas por red.
    sealed class Stats
    {
        public double GpuSum; public int GpuRuns; public double GpuMs;
        public float Iou = -1, Mae, EdgeMae, Flicker = -1;
        public byte[] Previous;
    }
    readonly List<Stats> _stats = new();
    // Una medida: el recorte exacto (con la franja del borde) y el de cada red, del mismo fotograma.
    sealed class Tick
    {
        public byte[] Truth;
        public byte[][] Mattes;
        public int Remaining;
        public bool Moving;
    }
    Tick _tick;
    float _nextMetrics, _nextTiming;

    GUIStyle _label, _small, _help, _toggle;

    void Awake() => _instance = this;

    void Start()
    {
        // El compositor del programa abriría la cámara elegida en el menú y gastaría GPU.
        var compositor = FindAnyObjectByType<PersonCompositor>();
        if (compositor != null) compositor.gameObject.SetActive(false);
        // El menú del programa (Tab) no pinta nada aquí y su botón tapa la barra.
        var menu = FindAnyObjectByType<ControlMenu>();
        if (menu != null) menu.gameObject.SetActive(false);

        var compositeShader = Resources.Load<Shader>("PersonComposite");
        _composite = new Material(compositeShader) { hideFlags = HideFlags.DontSave };
        _composite.SetFloat("_CamGamma", 1f);
        _lab = new Material(Shader.Find("Hidden/MatteStudio/CutoutLab")) { hideFlags = HideFlags.DontSave };
        _testPerson = Resources.Load<Texture2D>("TestPerson");
        _sceneBackground = Resources.Load<Texture2D>("Thumbnails/FloatingIslands");

        if (Set == LabSet.ModnetVsRvm)
        {
            _models.Add(new RvmLabModel(compositeShader));
            _models.Add(_improved = new ImprovedModnetLabModel(compositeShader, _lab.shader));
            _models.Add(new ModnetLabModel(compositeShader));
        }
        else
        {
            _models.Add(new CurrentLabModel(compositeShader));
            _models.Add(new RvmLabModel(compositeShader));
            _models.Add(new ModnetLabModel(compositeShader));
            _models.Add(new MulticlassLabModel(compositeShader));
        }
        foreach (var m in _models)
        {
            _stats.Add(new Stats());
            _views.Add(NewTexture(W, H, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB));
            if (m.Error != null) Debug.LogWarning($"CutoutLab: {m.Name}: {m.Error}");
        }
        _frame = NewTexture(W, H, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        _moved = NewTexture(W, H, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        _truth = NewTexture(W, H, RenderTextureFormat.R8, RenderTextureReadWrite.Linear);
        _truthBand = NewTexture(W, H, RenderTextureFormat.RG16, RenderTextureReadWrite.Linear);
        _backdrops = new Texture2D[BackdropFiles.Length];
#if UNITY_EDITOR
        for (int i = 0; i < BackdropFiles.Length; i++)
            if (BackdropFiles[i] != null)
                _backdrops[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/CutoutLab/Backdrops/{BackdropFiles[i]}.jpg");
#endif
        _cameras = PersonCompositor.Cameras();
        Debug.Log($"CutoutLab: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), " +
                  $"{(SystemInfo.supportsComputeShaders ? "GPUCompute" : "GPUPixel")}.");
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
        CloseCamera();
        foreach (var m in _models) m.Dispose();
        foreach (var rt in _views) { rt.Release(); Destroy(rt); }
        foreach (var rt in new[] { _frame, _moved, _truth, _truthBand }) if (rt != null) { rt.Release(); Destroy(rt); }
        if (_composite != null) Destroy(_composite);
        if (_lab != null) Destroy(_lab);
    }

    // --- Fuente --------------------------------------------------------------------------------------

    void UseTestPerson()
    {
        CloseCamera();
        ResetModels();
    }

    void UseCamera(string name)
    {
        CloseCamera();
        _cameraName = name;
        _camera = new WebCamTexture(name, CameraWidth, CameraHeight, CameraFps);
        _camera.Play();
        ResetModels();
        Debug.Log($"CutoutLab: abierta la webcam \"{name}\".");
    }

    void CloseCamera()
    {
        if (_camera == null) return;
        _camera.Stop();
        Destroy(_camera);
        _camera = null;
        _cameraName = null;
    }

    void ResetModels()
    {
        foreach (var m in _models) m.Reset();
        foreach (var s in _stats) { s.Previous = null; s.Iou = -1; s.Flicker = -1; s.GpuSum = 0; s.GpuRuns = 0; }
        _tick = null;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) _solo = -1;

        if (_camera != null)
        {
            if (_camera.didUpdateThisFrame && _camera.width > 16) NewFrame(_camera, PassFeedCamera, _camera.videoVerticallyMirrored);
        }
        else if (_testPerson != null && Time.unscaledTime >= _nextFrame)
        {
            _nextFrame = Time.unscaledTime + FrameInterval;
            if (_move) _moveClock += FrameInterval;
            MoveTestPerson();
            NewFrame(_moved, PassFeedTestPerson, false);
        }

        CollectTiming();
        if (_camera == null && Time.unscaledTime >= _nextMetrics)
        {
            _nextMetrics = Time.unscaledTime + MetricsInterval;
            RequestMetrics();
        }
        RenderViews();
    }

    void NewFrame(Texture source, int pass, bool flip)
    {
        float sourceAspect = (float)source.width / source.height, aspect = (float)W / H;
        Vector2 scale = sourceAspect > aspect ? new Vector2(aspect / sourceAspect, 1f) : new Vector2(1f, sourceAspect / aspect);
        Vector4 rect = new(scale.x, scale.y, (1f - scale.x) / 2f, (1f - scale.y) / 2f);
        if (flip) { rect.y = -rect.y; rect.w = 1f - rect.w; }
        _composite.SetVector("_FeedRect", rect);
        Shader.SetGlobalVector("_BlurTexel", new Vector4(1f / W, 1f / H));
        var backdrop = _backdrops[_backdrop];
        _composite.SetTexture("_Backdrop", backdrop != null ? backdrop : Texture2D.blackTexture);
        _composite.SetVector("_TestFeed", new Vector4(backdrop != null ? 1f : 0f, TestPersonNoise, Time.frameCount % 977, 1f));
        Graphics.Blit(source, _frame, _composite, pass);
        foreach (var m in _models) m.Run(_frame);
    }

    void RenderViews()
    {
        _lab.SetFloat("_Mode", _view == ViewError && _camera != null ? 0 : _view);
        _lab.SetTexture("_Truth", _truth);
        _lab.SetTexture("_Background", _sceneBackground != null ? _sceneBackground : Texture2D.grayTexture);
        _lab.SetVector("_ViewSize", new Vector4(W, H));
        for (int i = 0; i < _models.Count; i++)
        {
            _lab.SetTexture("_Matte", _models[i].Error == null ? _models[i].Matte : Texture2D.blackTexture);
            Graphics.Blit(_frame, _views[i], _lab, PassView);
        }
    }

    // --- Medidas -------------------------------------------------------------------------------------

    void CollectTiming()
    {
        for (int i = 0; i < _models.Count; i++)
        {
            var recorder = _models[i].Timing;
            if (!recorder.enabled) recorder.enabled = true;
            long ns = recorder.gpuElapsedNanoseconds;
            if (ns > 0) { _stats[i].GpuSum += ns / 1e6; _stats[i].GpuRuns++; }
        }
        if (Time.unscaledTime < _nextTiming) return;
        _nextTiming = Time.unscaledTime + 1f;
        foreach (var s in _stats)
        {
            if (s.GpuRuns > 0) s.GpuMs = s.GpuSum / s.GpuRuns;
            s.GpuSum = 0; s.GpuRuns = 0;
        }
    }

    // La persona de prueba, movida y escalada (sobre verde), y su recorte exacto con la franja del
    // borde. Se mueve despacio a un lado y a otro (±20 % del ancho), se acerca y se aleja (±10 %) y
    // sube y baja un poco, como alguien que se recoloca en la silla; siempre apoyada abajo.
    void MoveTestPerson()
    {
        float t = _moveClock;
        float scale = 1f, x = 0f, y = 0f;
        if (_move)
        {
            scale = 0.95f + 0.1f * Mathf.Sin(0.53f * t);
            x = 0.2f * Mathf.Sin(0.8f * t);
            y = -0.03f + 0.03f * Mathf.Sin(1.9f * t);
        }
        _lab.SetVector("_PersonRect", new Vector4(scale, scale, 0.5f + x - scale / 2f, y));
        Graphics.Blit(_testPerson, _moved, _lab, PassMove);
        Graphics.Blit(_moved, _truth, _lab, PassTruth);
        _lab.SetVector("_TruthTexel", new Vector4(1f / W, 1f / H));
        _lab.SetFloat("_BandRadius", Band);
        Graphics.Blit(_truth, _truthBand, _lab, PassBand);
    }

    void RequestMetrics()
    {
        if (_tick != null) return;
        var tick = new Tick { Mattes = new byte[_models.Count][], Remaining = 1, Moving = _move };
        for (int i = 0; i < _models.Count; i++) if (_models[i].Error == null) tick.Remaining++;
        _tick = tick;
        AsyncGPUReadback.Request(_truthBand, 0, request =>
        {
            if (!request.hasError) tick.Truth = request.GetData<byte>().ToArray();
            Done(tick);
        });
        for (int i = 0; i < _models.Count; i++)
        {
            if (_models[i].Error != null) continue;
            int k = i;
            AsyncGPUReadback.Request(_models[i].Matte, 0, request =>
            {
                if (!request.hasError) tick.Mattes[k] = request.GetData<byte>().ToArray();
                Done(tick);
            });
        }
    }

    void Done(Tick tick)
    {
        if (--tick.Remaining > 0) return;
        if (_tick == tick) _tick = null;
        if (_camera != null || tick.Truth == null) return;
        for (int i = 0; i < tick.Mattes.Length; i++)
            if (tick.Mattes[i] != null) Measure(_stats[i], tick.Mattes[i], tick.Truth, tick.Moving);
    }

    // Como PersonSegmentationTest: IoU de alfa > 0,5, error medio del alfa en toda la imagen y en la
    // franja del borde (truth: alfa exacto y franja, dos bytes por píxel), y con la persona quieta el
    // cambio medio en esa franja respecto a la medida anterior (con ruido de sensor, eso es parpadeo).
    static void Measure(Stats stats, byte[] matte, byte[] truth, bool moving)
    {
        int inter = 0, union = 0, band = 0;
        double mae = 0, edge = 0, flicker = 0;
        var previous = moving ? null : stats.Previous;
        for (int i = 0; i < matte.Length; i++)
        {
            float a = matte[i] / 255f, t = truth[2 * i] / 255f;
            bool pa = a > 0.5f, pt = t > 0.5f;
            if (pa && pt) inter++;
            if (pa || pt) union++;
            float e = Mathf.Abs(a - t);
            mae += e;
            if (truth[2 * i + 1] < 128) continue;
            band++;
            edge += e;
            if (previous != null) flicker += Mathf.Abs(matte[i] - previous[i]) / 255f;
        }
        stats.Iou = union > 0 ? (float)inter / union : 0f;
        stats.Mae = (float)(mae / matte.Length);
        stats.EdgeMae = (float)(edge / Math.Max(1, band));
        stats.Flicker = previous != null ? (float)(flicker / Math.Max(1, band)) : -1f;
        stats.Previous = moving ? null : matte;
    }

    // --- Interfaz ------------------------------------------------------------------------------------

    void OnGUI()
    {
        _label ??= new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, richText = true };
        _small ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
        _help ??= new GUIStyle(_small) { wordWrap = true };
        _toggle ??= new GUIStyle(GUI.skin.toggle) { fontSize = 15, fontStyle = FontStyle.Bold };
        float top = 64;
        var area = new Rect(0, top, Screen.width, Screen.height - top);

        if (_solo >= 0) DrawTile(_solo, Fit(area));
        else
        {
            float w = area.width / 2, h = area.height / 2;
            for (int i = 0; i < _views.Count; i++)
                DrawTile(i, Fit(new Rect(area.x + (i % 2) * w, area.y + (i / 2) * h, w, h)));
            // Con tres redes, el cuarto hueco lleva los interruptores del MODNet mejorado.
            if (_views.Count == 3 && _improved != null) DrawOptions(Fit(new Rect(area.x + w, area.y + h, w, h)));
        }
        DrawBar();
    }

    void DrawBar()
    {
        GUI.Box(new Rect(0, 0, Screen.width, 62), GUIContent.none);
        GUILayout.BeginArea(new Rect(8, 4, Screen.width - 16, 58));
        GUILayout.BeginHorizontal();
        GUILayout.Label("Fuente:", GUILayout.Width(52));
        if (GUILayout.Toggle(_camera == null, "Persona de prueba", "Button", GUILayout.Width(130)) && _camera != null) UseTestPerson();
        foreach (var name in _cameras)
            if (GUILayout.Toggle(_cameraName == name, name, "Button", GUILayout.MaxWidth(220)) && _cameraName != name) UseCamera(name);
        GUILayout.FlexibleSpace();
        if (_camera == null)
        {
            GUILayout.Label("Detrás:", GUILayout.Width(48));
            int b = GUILayout.Toolbar(_backdrop, BackdropNames, GUILayout.Width(380));
            if (b != _backdrop) { _backdrop = b; ResetModels(); }
            bool move = GUILayout.Toggle(_move, "Mover", "Button", GUILayout.Width(70));
            if (move != _move) { _move = move; ResetModels(); }
        }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label("Vista:", GUILayout.Width(52));
        _view = GUILayout.Toolbar(_view, ViewNames, GUILayout.Width(400));
        GUILayout.FlexibleSpace();
        GUILayout.Label(_solo >= 0 ? "Clic o Esc: volver a las cuatro" : "Clic en un recorte: verlo grande", _small);
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    void DrawTile(int i, Rect rect)
    {
        var m = _models[i];
        GUI.DrawTexture(rect, _views[i], ScaleMode.StretchToFill, false);
        var s = _stats[i];
        string title = $"{m.Name}  <color=#ffd27a>{m.License}</color>";
        string line = m.Error != null
            ? $"<color=#ff8080>{m.Error}</color>"
            : $"{(m is ImprovedModnetLabModel improved ? improved.Settings : m.Detail)} · GPU {s.GpuMs:F1} ms";
        string metrics = _camera == null && s.Iou >= 0
            ? $"IoU {s.Iou:F4} · error {s.Mae * 100:F2} % · borde {s.EdgeMae * 100:F1} %" +
              (s.Flicker >= 0 ? $" · parpadeo {s.Flicker * 100:F2} %" : "")
            : "";
        var box = new Rect(rect.x + 6, rect.y + 6, Mathf.Min(rect.width - 12, 520), metrics.Length > 0 ? 64 : 46);
        GUI.color = new Color(0, 0, 0, 0.6f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(box.x + 8, box.y + 3, box.width - 16, 22), $"{i + 1}. {title}", _label);
        GUI.Label(new Rect(box.x + 8, box.y + 23, box.width - 16, 20), line, _small);
        if (metrics.Length > 0) GUI.Label(new Rect(box.x + 8, box.y + 41, box.width - 16, 20), metrics, _small);

        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
        {
            _solo = _solo >= 0 ? -1 : i;
            e.Use();
        }
    }

    void DrawOptions(Rect rect)
    {
        GUI.color = new Color(1, 1, 1, 0.06f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(rect.x + 16, rect.y + 12, rect.width - 32, rect.height - 24));
        GUILayout.Label("MODNet mejorado", _label);
        var m = _improved;
        m.HighRes = Option(m.HighRes, "Resolución 896×512",
            "La imagen con el lado corto a 512, el tamaño para el que se hizo MODNet (la normal va a 512×288). Más detalle en manos y dedos; más GPU.");
        m.Stabilize = Option(m.Stabilize, "Estabilizar según el movimiento",
            "Cambia al momento donde algo se mueve o la red repite lo nuevo dos veces seguidas; donde la red cambia de opinión de un fotograma a otro (la silla de detrás que parpadea), poco a poco.");
        m.Clean = Option(m.Clean, "Limpiar semitransparentes",
            "Quita restos flojos del fondo y rellena lo casi opaco de la persona.");
        m.Fuse = Option(m.Fuse, "Combinar con MediaPipe",
            "Solo deja lo que tiene a la persona de la red actual cerca. Quita fondo colado, pero puede cortar una mano que MediaPipe no ve.");
        GUILayout.EndArea();
    }

    bool Option(bool value, string title, string help)
    {
        GUILayout.Space(6);
        bool changed = GUILayout.Toggle(value, " " + title, _toggle);
        GUILayout.Label(help, _help);
        return changed;
    }

    static Rect Fit(Rect r)
    {
        float aspect = (float)W / H;
        float w = Mathf.Min(r.width, r.height * aspect), h = w / aspect;
        return new Rect(r.x + (r.width - w) / 2, r.y + (r.height - h) / 2, w, h);
    }

    static RenderTexture NewTexture(int width, int height, RenderTextureFormat format, RenderTextureReadWrite readWrite)
    {
        var rt = new RenderTexture(width, height, 0, format, readWrite)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
        };
        rt.Create();
        return rt;
    }
}
