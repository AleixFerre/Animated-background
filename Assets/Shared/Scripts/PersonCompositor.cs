using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>
/// Mete a la persona en el fondo, dentro del propio programa: abre la webcam elegida en el menú,
/// recorta a la persona con <see cref="PersonSegmenter"/> (una red neuronal pequeña en la GPU, en
/// este ordenador; la imagen no sale de aquí) y la pinta sobre la escena en la imagen que sale por
/// la cámara virtual, iluminada con la luz de la escena.
///
/// Por fotograma nuevo de la cámara: se copia a <c>_frame</c> (recortada a 16:9) y la red busca a la
/// persona a 256×144. Al componer, PersonComposite.shader afina el borde a resolución completa con
/// la imagen (pase 0) y la ilumina; es un shader barato, sin IA:
///  - Balance de blancos y exposición hacia el color y brillo medios de la escena.
///  - Una normal estimada a partir del recorte desenfocado (el contorno como relieve), con la que
///    se sombrea el lado contrario a la luz principal y cada lado toma el color de la escena que
///    tiene en esa dirección.
///  - Luz de borde del color de la luz principal y "light wrap" del fondo en el contorno.
/// La intensidad de cada cosa se ajusta por escena con <see cref="PersonLighting"/>.
/// Si nadie pinta (persona oculta o nada que componer) la red no se ejecuta.
///
/// Se crea solo al arrancar (como <see cref="SceneSwitcher"/>). Tecla P: mostrar u ocultar a la
/// persona. Si no hay cámara no hace nada. Lo llama <see cref="Supersampler"/> tras cada fotograma.
///
/// En vez de la cámara puede usar la persona de prueba (Resources/TestPerson.png, una persona
/// renderizada sobre verde, que se pone delante de una pared como si fuera una webcam y pasa por la
/// misma red): se elige en el menú (<see cref="ControlMenu"/>) y el ejecutable recuerda la elección
/// y la cámara. En el Editor, Play empieza siempre con la persona de prueba (para probar y hacer
/// capturas sin grabar a nadie) salvo que se quite en Tools › Animated Background › Persona de
/// prueba en el Editor, y lo que se elija en el menú no se guarda.
///
/// Opciones de línea de comandos (para medir el coste):
///   -mattestudio-timing      escribe en el log cada 5 s lo que tarda (GPU y CPU) por fotograma.
///   -mattestudio-benchmark   lo mismo con la persona de prueba (nunca abre la cámara) y sale a los 40 s.
/// </summary>
// _instance lo pone y lo quita el propio componente (Awake / OnDisable).
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class PersonCompositor : MonoBehaviour
{
    const int CameraWidth = 1920, CameraHeight = 1080, CameraFps = 30;
    const float TestFrameInterval = 1f / CameraFps; // la persona de prueba "llega" como una cámara a 30 fps
    const float TestPersonNoise = 0.03f;            // ruido de sensor de la persona de prueba (±1,5 %)
    const float CameraTimeout = 6f;                 // sin fotogramas en este tiempo: la cámara no se ha podido abrir
    public const int PassRefine = 0;
    const int PassBlur = 1, PassComposite = 2, PassFeedCamera = 3, PassFeedTestPerson = 4;
    // Afinado del borde (pase 0): sigma espacial de 1 texel de la máscara, sigma de color 0,08 (algo
    // más que lo mejor en la prueba, 0,05, para que el ruido de una webcam real no lo vuelva ruidoso)
    // y contraste del borde entre 0,3 y 0,7. Ajustados con la prueba numérica (PersonSegmentationTest).
    public static readonly Vector4 RefineParams = new(1f / (2f * 1f * 1f), 1f / (2f * 0.08f * 0.08f), 0.3f, 0.7f);

    public const string TestFeedPrefKey = "AnimatedBackground.PersonTestFeed";
    const string SourcePrefKey = "AnimatedBackground.PersonSource"; // "test" o "camera" (solo el ejecutable)
    const string CameraPrefKey = "MatteStudio.Camera";                 // nombre de la webcam elegida (solo el ejecutable)

    // Nuestra cámara virtual (y su nombre antiguo, por si sigue registrada así): usarla sería un bucle.
    static readonly string[] OwnCameraNames = { "Matte Studio Camera", "Vivistage Camera", "Fondo animado" }; // y sus nombres antiguos

    static PersonCompositor _instance;

    /// <summary>Sale la persona de prueba y no hay ninguna cámara abierta (lo comprueba PersonTestShot).</summary>
    public static bool ShowingTestPerson =>
        _instance != null && _instance._camera == null && _instance._useTestPerson && _instance._testPerson != null;

    /// <summary>Se ha elegido la persona de prueba en vez de la cámara.</summary>
    public static bool UsingTestPerson => _instance != null && _instance._useTestPerson;

    /// <summary>La webcam elegida (o la que se usará al elegir "cámara"); null si no hay ninguna.</summary>
    public static string CameraName => _instance != null ? _instance._cameraName : null;

    /// <summary>La cámara elegida no da imagen (no existe, la usa otro programa o no hay permiso).</summary>
    public static bool CameraFailed => _instance != null && _instance._cameraFailed;

    /// <summary>Persona visible (tecla P). Las miniaturas de las escenas se hacen sin ella.</summary>
    public static bool Visible
    {
        get => _instance != null && _instance._visible;
        set { if (_instance != null) _instance._visible = value; }
    }

    /// <summary>Las webcams que se pueden elegir (sin nuestra cámara virtual).</summary>
    public static string[] Cameras() =>
        Array.ConvertAll(Array.FindAll(WebCamTexture.devices, d => !IsOwnCamera(d.name)), d => d.name);

    static bool IsOwnCamera(string name) =>
        Array.Exists(OwnCameraNames, own => name.Contains(own)) || Array.IndexOf(OwnCameraRegisteredNames(), name) >= 0;

    static string[] _ownRegisteredNames;

    // En Windows nuestra cámara se reconoce también por el CLSID del filtro Unity Capture
    // (Tools/VirtualCamera/Source/UnityCaptureFilter.cpp; cambia el final según 32/64 bits y el número de
    // cámara): se buscan los nombres con que está registrada, así sigue siendo la nuestra aunque se
    // registrara con otro nombre en una versión anterior. WebCamTexture solo da el nombre, no el id.
    static string[] OwnCameraRegisteredNames()
    {
        if (_ownRegisteredNames != null) return _ownRegisteredNames;
        var names = new System.Collections.Generic.List<string>();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        try { WindowsOwnCameraNames(names); }
        catch (Exception e) { Debug.LogWarning($"No se pudo leer el registro de cámaras: {e.Message}"); }
#endif
        return _ownRegisteredNames = names.ToArray();
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    const string OwnCameraClsidPrefix = "{5C2CD55C-92AD-4999-8666-912BD3E7";
    const string VideoInputDevices = @"CLSID\{860BB310-5D01-11d0-BD3B-00A0C911CE86}\Instance";
    static readonly IntPtr HKEY_CLASSES_ROOT = new(unchecked((int)0x80000000));
    const int KEY_READ = 0x20019;

    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int RegOpenKeyExW(IntPtr hKey, string subKey, int options, int samDesired, out IntPtr result);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int RegEnumKeyExW(IntPtr hKey, int index, System.Text.StringBuilder name, ref int nameLength,
        IntPtr reserved, IntPtr cls, IntPtr clsLength, IntPtr lastWrite);
    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int RegGetValueW(IntPtr hKey, string subKey, string value, int flags, IntPtr type,
        System.Text.StringBuilder data, ref int dataBytes);
    [System.Runtime.InteropServices.DllImport("advapi32.dll")]
    static extern int RegCloseKey(IntPtr hKey);

    static void WindowsOwnCameraNames(System.Collections.Generic.List<string> names)
    {
        if (RegOpenKeyExW(HKEY_CLASSES_ROOT, VideoInputDevices, 0, KEY_READ, out var key) != 0) return;
        try
        {
            for (int i = 0; ; i++)
            {
                var clsid = new System.Text.StringBuilder(64);
                int length = clsid.Capacity;
                if (RegEnumKeyExW(key, i, clsid, ref length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != 0) break;
                if (!clsid.ToString().StartsWith(OwnCameraClsidPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                var name = new System.Text.StringBuilder(256);
                int bytes = name.Capacity * 2;
                const int RRF_RT_REG_SZ = 0x2;
                if (RegGetValueW(key, clsid.ToString(), "FriendlyName", RRF_RT_REG_SZ, IntPtr.Zero, name, ref bytes) == 0)
                    names.Add(name.ToString());
            }
        }
        finally { RegCloseKey(key); }
    }
#endif

    /// <summary>Usa la persona de prueba (true) o la webcam elegida (false).</summary>
    public static void UseTestPerson(bool testPerson)
    {
        if (_instance == null || _instance._benchmark) return;
        // Ya está, salvo que se pida la cámara y no se pudiera abrir.
        if (_instance._useTestPerson == testPerson && (testPerson || (_instance._camera != null && !_instance._cameraFailed))) return;
        _instance._useTestPerson = testPerson;
        _instance.Save();
        _instance.OpenSource();
    }

    /// <summary>Usa esta webcam (la abre aunque estuviera la persona de prueba).</summary>
    public static void UseCamera(string name)
    {
        if (_instance == null || _instance._benchmark) return;
        _instance._cameraName = name;
        _instance._useTestPerson = false;
        _instance._cameraFailed = false;
        _instance.Save();
        _instance.OpenSource();
    }

    WebCamTexture _camera;
    Texture2D _testPerson;
    string _cameraName;
    bool _cameraFailed;
    float _cameraOpenedAt, _nextTestFrame;
    Material _material;
    PersonSegmenter _segmenter;
    RenderTexture _frame, _matteFull;
    RenderTexture _scene, _sceneSmall, _sceneBlur, _sceneEnv, _matte, _matteSoft, _matteWide;
    Vector2Int _outputSize = new(1280, 720);
    bool _hasMask;
    int _lastCompositeFrame = -10;
    PersonLighting _settings;
    PersonLighting _defaults;
    Light _key;
    bool _visible = true;
    bool _useTestPerson;

    // Medida del coste (-mattestudio-timing / -mattestudio-benchmark).
    bool _timing, _benchmark;
    readonly CustomSampler _compositeSampler = CustomSampler.Create("MatteStudio.PersonComposite", true);
    readonly Stopwatch _cpu = new();
    double _segGpu, _compGpu, _cpuMs, _cpuMax;
    int _segRuns, _compRuns, _frames;
    float _nextReport, _quitAt;

    static readonly int CamTexId = Shader.PropertyToID("_CamTex");
    static readonly int MatteId = Shader.PropertyToID("_Matte");
    static readonly int MaskId = Shader.PropertyToID("_Mask");
    static readonly int GuideId = Shader.PropertyToID("_Guide");
    static readonly int MaskSizeId = Shader.PropertyToID("_MaskSize");
    static readonly int RefineId = Shader.PropertyToID("_Refine");
    static readonly int FeedRectId = Shader.PropertyToID("_FeedRect");
    static readonly int TestFeedId = Shader.PropertyToID("_TestFeed");
    static readonly int SceneBlurId = Shader.PropertyToID("_SceneBlur");
    static readonly int SceneEnvId = Shader.PropertyToID("_SceneEnv");
    static readonly int MatteSoftId = Shader.PropertyToID("_MatteSoft");
    static readonly int MatteWideId = Shader.PropertyToID("_MatteWide");
    static readonly int KeyDirId = Shader.PropertyToID("_KeyDir");
    static readonly int KeyColorId = Shader.PropertyToID("_KeyColor");
    static readonly int ParamsAId = Shader.PropertyToID("_ParamsA");
    static readonly int ParamsBId = Shader.PropertyToID("_ParamsB");
    static readonly int ExposureRangeId = Shader.PropertyToID("_ExposureRange");
    static readonly int BlurTexelId = Shader.PropertyToID("_BlurTexel");
    static readonly int CamGammaId = Shader.PropertyToID("_CamGamma");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<PersonCompositor>() != null) return;
        var go = new GameObject(nameof(PersonCompositor));
        DontDestroyOnLoad(go);
        go.AddComponent<PersonCompositor>();
    }

    void Awake()
    {
        _instance = this;
        _defaults = gameObject.AddComponent<PersonLighting>();
        _defaults.enabled = false;
        var args = Environment.GetCommandLineArgs();
        _benchmark = Array.IndexOf(args, "-mattestudio-benchmark") >= 0;
        _timing = _benchmark || Array.IndexOf(args, "-mattestudio-timing") >= 0;
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        FindSceneLighting();

        var shader = Resources.Load<Shader>("PersonComposite");
        if (shader == null) { Debug.LogWarning("PersonCompositor: falta Resources/PersonComposite.shader"); return; }
        _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        _material.SetFloat(CamGammaId, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f);
        _segmenter = PersonSegmenter.Create(_material);

#if UNITY_EDITOR
        _useTestPerson = UnityEditor.EditorPrefs.GetBool(TestFeedPrefKey, true);
#else
        _useTestPerson = PlayerPrefs.GetString(SourcePrefKey, "camera") == "test";
        _cameraName = PlayerPrefs.GetString(CameraPrefKey, "");
#endif
        if (_benchmark) _useTestPerson = true; // midiendo nunca se abre la cámara
        if (_timing)
        {
            _nextReport = Time.unscaledTime + 5f;
            _quitAt = _benchmark ? Time.unscaledTime + 40f : float.PositiveInfinity;
            Debug.Log($"PersonCompositor: midiendo ({SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, " +
                      $"GPU recorder {(SystemInfo.supportsGpuRecorder ? "sí" : "no")}).");
        }
        OpenSource();
    }

    void Save()
    {
        if (Application.isEditor) return;
        PlayerPrefs.SetString(SourcePrefKey, _useTestPerson ? "test" : "camera");
        if (!string.IsNullOrEmpty(_cameraName)) PlayerPrefs.SetString(CameraPrefKey, _cameraName);
        PlayerPrefs.Save();
    }

    // Abre la fuente elegida y cierra la otra.
    void OpenSource()
    {
        StopAllCoroutines();
        CloseCamera();
        _hasMask = false;
        _segmenter?.ResetHistory();
        _cameraFailed = false;
        // La webcam elegida si sigue conectada; si no, la primera (sin nuestra cámara virtual).
        var cameras = Cameras();
        if (string.IsNullOrEmpty(_cameraName) || Array.IndexOf(cameras, _cameraName) < 0)
            _cameraName = cameras.Length > 0 ? cameras[0] : null;

        if (_useTestPerson)
        {
            if (_testPerson == null) _testPerson = Resources.Load<Texture2D>("TestPerson");
            if (_testPerson == null) Debug.LogWarning("PersonCompositor: falta Resources/TestPerson.png");
            _nextTestFrame = 0f;
            return;
        }
        if (_cameraName == null) { Debug.Log("PersonCompositor: no hay ninguna webcam; el fondo sale sin persona."); return; }
        StartCoroutine(OpenCamera(_cameraName));
    }

    IEnumerator OpenCamera(string name)
    {
        // macOS pide permiso para la cámara (en Windows y Linux ya está concedido).
        if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
        if (!Application.HasUserAuthorization(UserAuthorization.WebCam)) { Fail(name); yield break; }
        _camera = new WebCamTexture(name, CameraWidth, CameraHeight, CameraFps);
        _camera.Play();
        _cameraOpenedAt = Time.unscaledTime;
        Debug.Log($"PersonCompositor: abierta la webcam \"{name}\".");
    }

    void Fail(string name)
    {
        if (_cameraFailed) return;
        _cameraFailed = true;
        Debug.LogWarning($"PersonCompositor: la webcam \"{name}\" no da imagen.");
        ControlMenu.Toast(UiText.Get("camera.open_failed", name));
    }

    void CloseCamera()
    {
        if (_camera == null) return;
        _camera.Stop();
        Destroy(_camera);
        _camera = null;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_instance == this) _instance = null;
        CloseCamera();
        _segmenter?.Dispose();
        _segmenter = null;
        foreach (var rt in new[] { _frame, _matteFull, _scene, _sceneSmall, _sceneBlur, _sceneEnv, _matte, _matteSoft, _matteWide })
            if (rt != null) { rt.Release(); Destroy(rt); }
        if (_material != null) Destroy(_material);
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.pKey.wasPressedThisFrame && !ControlMenu.Typing) _visible = !_visible;
        if (_timing) _cpu.Restart();

        if (_camera != null)
        {
            // En reposo (IdleMode: nadie usa la cámara virtual) se suelta la webcam, que apaga su luz;
            // al volver se abre otra vez. Cargar una escena también la para: se vuelve a poner en marcha.
            if (_camera.isPlaying != IdleMode.Rendering)
            {
                if (IdleMode.Rendering) { _camera.Play(); _cameraOpenedAt = Time.unscaledTime; }
                else _camera.Stop();
            }
            if (IdleMode.Rendering)
            {
                if (_camera.width > 16) _cameraFailed = false;
                else if (Time.unscaledTime - _cameraOpenedAt > CameraTimeout) Fail(_cameraName);
            }
        }

        // Solo se busca a la persona si alguien la va a pintar (el fotograma anterior se compuso).
        bool wanted = _visible && _segmenter != null && Time.frameCount - _lastCompositeFrame <= 2;
        if (wanted && _camera != null && _camera.didUpdateThisFrame && _camera.width > 16)
            NewFrame(_camera, PassFeedCamera, _camera.videoVerticallyMirrored);
        else if (wanted && _useTestPerson && _testPerson != null && Time.unscaledTime >= _nextTestFrame)
        {
            _nextTestFrame = Time.unscaledTime + TestFrameInterval;
            NewFrame(_testPerson, PassFeedTestPerson, false);
        }

        if (_timing) Report();
    }

    // Copia el fotograma (recortado al 16:9 de la salida) y busca en él a la persona.
    void NewFrame(Texture source, int pass, bool flip)
    {
        Ensure(ref _frame, _outputSize.x, _outputSize.y, RenderTextureFormat.ARGB32);
        float sourceAspect = (float)source.width / source.height, aspect = (float)_frame.width / _frame.height;
        Vector2 scale = sourceAspect > aspect ? new Vector2(aspect / sourceAspect, 1f) : new Vector2(1f, sourceAspect / aspect);
        Vector4 rect = new(scale.x, scale.y, (1f - scale.x) / 2f, (1f - scale.y) / 2f);
        if (flip) { rect.y = -rect.y; rect.w = 1f - rect.w; }
        _material.SetVector(FeedRectId, rect);
        Shader.SetGlobalVector(BlurTexelId, new Vector4(1f / _frame.width, 1f / _frame.height)); // global, como en Composite
        _material.SetVector(TestFeedId, new Vector4(0f, TestPersonNoise, Time.frameCount % 977, 0f));
        Graphics.Blit(source, _frame, _material, pass);
        _segmenter.Run(_frame);
        _hasMask = true;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => FindSceneLighting();

    void FindSceneLighting()
    {
        _settings = _defaults;
        foreach (var candidate in FindObjectsByType<PersonLighting>())
            if (candidate != _defaults) { _settings = candidate; break; }
        _key = _settings.keyLight != null ? _settings.keyLight : RenderSettings.sun;
        if (_key != null && _key.type == LightType.Directional) return;
        _key = null;
        foreach (var light in FindObjectsByType<Light>())
            if (light.type == LightType.Directional && light.isActiveAndEnabled && (_key == null || light.intensity > _key.intensity))
                _key = light;
    }

    /// <summary>Pinta a la persona sobre `output` (llamado tras escribir cada fotograma).</summary>
    public static void Process(CommandBuffer command, RenderTexture output, Camera view)
    {
        if (_instance != null) _instance.Composite(command, output, view);
    }

    void Composite(CommandBuffer command, RenderTexture output, Camera view)
    {
        if (!_visible || _material == null || _segmenter == null) return;
        _lastCompositeFrame = Time.frameCount;
        _outputSize = new Vector2Int(output.width, output.height);
        if (!_hasMask || _frame == null || (_camera == null && !_useTestPerson)) return;
        if (_timing) _cpu.Start();
        command.BeginSample(_compositeSampler);
        Ensure(ref _matteFull, output.width, output.height, RenderTextureFormat.R8);
        Ensure(ref _scene, output.width, output.height, RenderTextureFormat.ARGBHalf);
        Ensure(ref _sceneSmall, output.width / 4, output.height / 4, RenderTextureFormat.ARGBHalf);
        Ensure(ref _sceneBlur, output.width / 16, output.height / 16, RenderTextureFormat.ARGBHalf);
        Ensure(ref _sceneEnv, 16, 9, RenderTextureFormat.ARGBHalf);
        Ensure(ref _matte, 640, 360, RenderTextureFormat.RHalf);
        Ensure(ref _matteSoft, 320, 180, RenderTextureFormat.RHalf);
        Ensure(ref _matteWide, 80, 45, RenderTextureFormat.RHalf);

        var s = _settings != null ? _settings : _defaults;
        Vector3 keyDir = new(0.35f, 0.55f, 0.75f);
        Color keyColor = Color.white;
        if (_key != null && view != null)
        {
            // Hacia la luz, en espacio de cámara (+z hacia quien mira).
            keyDir = view.worldToCameraMatrix.MultiplyVector(-_key.transform.forward).normalized;
            var c = _key.color.linear;
            float luma = Mathf.Max(0.05f, 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b);
            keyColor = c / luma;
        }
        _material.SetTexture(CamTexId, _frame);
        _material.SetTexture(MatteId, _matteFull);
        _material.SetTexture(MaskId, _segmenter.Mask);
        _material.SetTexture(GuideId, _segmenter.Guide);
        _material.SetVector(MaskSizeId, new Vector4(PersonSegmenter.Width, PersonSegmenter.Height, 1f / PersonSegmenter.Width, 1f / PersonSegmenter.Height));
        _material.SetVector(RefineId, RefineParams);
        _material.SetVector(KeyDirId, keyDir);
        _material.SetColor(KeyColorId, keyColor);
        _material.SetVector(ParamsAId, new Vector4(s.whiteBalance, s.exposure, s.exposureReference, s.keyShading));
        _material.SetVector(ParamsBId, new Vector4(s.environmentTint, s.rim, s.lightWrap, 0f));
        _material.SetVector(ExposureRangeId, s.exposureRange);

        // Escena: copia (se lee y se escribe la misma textura) y versión muy desenfocada.
        command.Blit(output, _scene);
        command.Blit(_scene, _sceneSmall);
        command.SetGlobalVector(BlurTexelId, new Vector4(1f / _sceneSmall.width, 1f / _sceneSmall.height));
        command.Blit(_sceneSmall, _sceneBlur, _material, PassBlur);
        command.SetGlobalVector(BlurTexelId, new Vector4(4f / _sceneBlur.width, 4f / _sceneBlur.height));
        command.Blit(_sceneBlur, _sceneEnv, _material, PassBlur);

        // Recorte afinado a resolución completa, y a menos resolución con dos desenfoques: fino
        // (contorno) y ancho (volumen).
        command.Blit(_frame, _matteFull, _material, PassRefine);
        command.Blit(_matteFull, _matte);
        command.SetGlobalVector(BlurTexelId, new Vector4(1f / _matte.width, 1f / _matte.height));
        command.Blit(_matte, _matteSoft, _material, PassBlur);
        command.SetGlobalVector(BlurTexelId, new Vector4(4f / _matteSoft.width, 4f / _matteSoft.height));
        command.Blit(_matteSoft, _matteWide, _material, PassBlur);

        command.SetGlobalTexture(SceneBlurId, _sceneBlur);
        command.SetGlobalTexture(SceneEnvId, _sceneEnv);
        command.SetGlobalTexture(MatteSoftId, _matteSoft);
        command.SetGlobalTexture(MatteWideId, _matteWide);
        command.Blit(_scene, output, _material, PassComposite);
        command.EndSample(_compositeSampler);
        if (_timing) _cpu.Stop();
    }

    // Media de los últimos 5 s en el log: GPU de la red (por ejecución) y de la composición (por
    // fotograma), y CPU de este componente por fotograma.
    void Report()
    {
        _cpuMs += _cpu.Elapsed.TotalMilliseconds;
        _cpuMax = Math.Max(_cpuMax, _cpu.Elapsed.TotalMilliseconds);
        _frames++;
        long seg = _segmenter != null ? _segmenter.Timing.gpuElapsedNanoseconds : 0;
        long comp = _compositeSampler.GetRecorder().gpuElapsedNanoseconds;
        if (seg > 0) { _segGpu += seg / 1e6; _segRuns++; }
        if (comp > 0) { _compGpu += comp / 1e6; _compRuns++; }
        if (Time.unscaledTime < _nextReport) return;
        Debug.Log($"PersonCompositor timing: segmentación GPU {_segGpu / Math.Max(1, _segRuns):F3} ms × {_segRuns}, " +
                  $"composición GPU {_compGpu / Math.Max(1, _compRuns):F3} ms × {_compRuns}, " +
                  $"CPU {_cpuMs / Math.Max(1, _frames):F3} ms/fotograma (máx. {_cpuMax:F1}), {_frames / 5f:F1} fps");
        _segGpu = _compGpu = _cpuMs = _cpuMax = 0;
        _segRuns = _compRuns = _frames = 0;
        _nextReport = Time.unscaledTime + 5f;
        if (Time.unscaledTime >= _quitAt) Application.Quit();
    }

    void OnApplicationFocus(bool focus)
    {
        // Los recorders se activan solos al pedirlos; se dejan activados mientras se mide.
        if (!_timing) return;
        if (_segmenter != null) _segmenter.Timing.enabled = true;
        _compositeSampler.GetRecorder().enabled = true;
    }

    static void Ensure(ref RenderTexture rt, int width, int height, RenderTextureFormat format)
    {
        if (rt != null && rt.width == width && rt.height == height) return;
        if (rt != null) { rt.Release(); Destroy(rt); }
        rt = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        rt.Create();
    }
}
