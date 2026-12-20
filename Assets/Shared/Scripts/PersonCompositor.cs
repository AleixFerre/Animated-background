using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Mete a la persona en el fondo, dentro del propio programa: abre la cámara de NVIDIA Broadcast
/// (con "Sustitución de fondo" por una imagen verde, que pone <see cref="BroadcastGreenScreen"/>), quita el verde y la pinta sobre la escena en
/// la imagen que sale por la cámara virtual, iluminada con la luz de la escena.
///
/// La iluminación es un shader barato, sin IA (Resources/PersonComposite.shader):
///  - Balance de blancos y exposición hacia el color y brillo medios de la escena.
///  - Una normal estimada a partir del recorte desenfocado (el contorno como relieve), con la que
///    se sombrea el lado contrario a la luz principal y cada lado toma el color de la escena que
///    tiene en esa dirección.
///  - Luz de borde del color de la luz principal y "light wrap" del fondo en el contorno.
/// La intensidad de cada cosa se ajusta por escena con <see cref="PersonLighting"/>.
///
/// Se crea solo al arrancar (como <see cref="SceneSwitcher"/>). Tecla P: mostrar u ocultar a la
/// persona. Si no encuentra la cámara no hace nada. Lo llama <see cref="Supersampler"/> tras cada
/// fotograma.
///
/// En vez de la cámara puede usar la persona de prueba (Resources/TestPerson.png, una persona
/// renderizada sobre verde): se elige en el menú (<see cref="ControlMenu"/>) y el ejecutable recuerda
/// la elección. En el Editor, Play empieza siempre con la persona de prueba (para probar y hacer
/// capturas sin grabar a nadie) salvo que se quite en Tools › Animated Background › Persona de
/// prueba en el Editor, y lo que se elija en el menú no se guarda.
/// </summary>
// _instance lo pone y lo quita el propio componente (Awake / OnDisable).
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class PersonCompositor : MonoBehaviour
{
    const string DeviceName = "Camera (NVIDIA Broadcast)";
    const int CameraWidth = 1920, CameraHeight = 1080, CameraFps = 30;

    public const string TestFeedPrefKey = "AnimatedBackground.PersonTestFeed";
    const string SourcePrefKey = "AnimatedBackground.PersonSource"; // "test" o "camera" (solo el ejecutable)

    static PersonCompositor _instance;

    /// <summary>Sale la persona de prueba y no hay ninguna cámara abierta (lo comprueba PersonTestShot).</summary>
    public static bool ShowingTestPerson =>
        _instance != null && _instance._camera == null && _instance._source is Texture2D;

    /// <summary>Se ha elegido la persona de prueba en vez de la cámara.</summary>
    public static bool UsingTestPerson => _instance != null && _instance._useTestPerson;

    /// <summary>Persona visible (tecla P). Las miniaturas de las escenas se hacen sin ella.</summary>
    public static bool Visible
    {
        get => _instance != null && _instance._visible;
        set { if (_instance != null) _instance._visible = value; }
    }

    /// <summary>Usa la persona de prueba (true) o la cámara de NVIDIA Broadcast (false).</summary>
    public static void UseTestPerson(bool testPerson)
    {
        if (_instance == null) return;
        // Ya está, salvo que se pida la cámara y no se pudiera abrir (Broadcast estaba cerrado).
        if (_instance._useTestPerson == testPerson && (testPerson || _instance._camera != null)) return;
        _instance._useTestPerson = testPerson;
        if (!Application.isEditor)
        {
            PlayerPrefs.SetString(SourcePrefKey, testPerson ? "test" : "camera");
            PlayerPrefs.Save();
        }
        _instance.OpenSource();
    }

    WebCamTexture _camera;
    Texture _source; // la webcam o la persona de prueba
    Material _material;
    RenderTexture _scene, _sceneSmall, _sceneBlur, _sceneEnv, _matte, _matteSoft, _matteWide;
    PersonLighting _settings;
    PersonLighting _defaults;
    Light _key;
    bool _visible = true;
    bool _useTestPerson;

    static readonly int CamTexId = Shader.PropertyToID("_CamTex");
    static readonly int SceneBlurId = Shader.PropertyToID("_SceneBlur");
    static readonly int SceneEnvId = Shader.PropertyToID("_SceneEnv");
    static readonly int MatteSoftId = Shader.PropertyToID("_MatteSoft");
    static readonly int MatteWideId = Shader.PropertyToID("_MatteWide");
    static readonly int KeyDirId = Shader.PropertyToID("_KeyDir");
    static readonly int KeyColorId = Shader.PropertyToID("_KeyColor");
    static readonly int ParamsAId = Shader.PropertyToID("_ParamsA");
    static readonly int ParamsBId = Shader.PropertyToID("_ParamsB");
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
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        FindSceneLighting();

        var shader = Resources.Load<Shader>("PersonComposite");
        if (shader == null) { Debug.LogWarning("PersonCompositor: falta Resources/PersonComposite.shader"); return; }
        _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        _material.SetFloat(CamGammaId, QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f : 0f);

#if UNITY_EDITOR
        _useTestPerson = UnityEditor.EditorPrefs.GetBool(TestFeedPrefKey, true);
#else
        _useTestPerson = PlayerPrefs.GetString(SourcePrefKey, "camera") == "test";
#endif
        OpenSource();
    }

    // Abre la fuente elegida y cierra la otra.
    void OpenSource()
    {
        CloseCamera();
        _source = null;
        if (_useTestPerson)
        {
            _source = Resources.Load<Texture2D>("TestPerson");
            if (_source == null) Debug.LogWarning("PersonCompositor: falta Resources/TestPerson.png");
            return;
        }
        // Broadcast tiene que poner a la persona sobre el verde que se quita aquí.
        BroadcastGreenScreen.Apply(ok =>
        {
            if (!ok) ControlMenu.Toast(UiText.Get("toast.broadcast_not_responding"));
        });
        foreach (var device in WebCamTexture.devices)
        {
            if (device.name != DeviceName) continue;
            _camera = new WebCamTexture(device.name, CameraWidth, CameraHeight, CameraFps);
            _camera.Play();
            _source = _camera;
            break;
        }
        if (_camera == null) Debug.Log($"PersonCompositor: no hay \"{DeviceName}\"; el fondo sale sin persona.");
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
        _source = null;
        foreach (var rt in new[] { _scene, _sceneSmall, _sceneBlur, _sceneEnv, _matte, _matteSoft, _matteWide })
            if (rt != null) { rt.Release(); Destroy(rt); }
        if (_material != null) Destroy(_material);
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.pKey.wasPressedThisFrame) _visible = !_visible;
        // En reposo (IdleMode: nadie usa la cámara virtual) se suelta la webcam, que apaga su luz;
        // al volver se abre otra vez. Cargar una escena también la para: se vuelve a poner en marcha.
        if (_camera != null && _camera.isPlaying != IdleMode.Rendering)
        {
            if (IdleMode.Rendering) _camera.Play();
            else _camera.Stop();
        }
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
        if (!_visible || _material == null || _source == null || _source.width < 100) return;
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
        _material.SetTexture(CamTexId, _source);
        _material.SetVector(KeyDirId, keyDir);
        _material.SetColor(KeyColorId, keyColor);
        _material.SetVector(ParamsAId, new Vector4(s.whiteBalance, s.exposure, s.exposureReference, s.keyShading));
        _material.SetVector(ParamsBId, new Vector4(s.environmentTint, s.rim, s.lightWrap, 0f));
        _material.SetVector("_ExposureRange", s.exposureRange);

        // Escena: copia (se lee y se escribe la misma textura) y versión muy desenfocada.
        command.Blit(output, _scene);
        command.Blit(_scene, _sceneSmall);
        command.SetGlobalVector(BlurTexelId, new Vector4(1f / _sceneSmall.width, 1f / _sceneSmall.height));
        command.Blit(_sceneSmall, _sceneBlur, _material, 1);
        command.SetGlobalVector(BlurTexelId, new Vector4(4f / _sceneBlur.width, 4f / _sceneBlur.height));
        command.Blit(_sceneBlur, _sceneEnv, _material, 1);

        // Recorte a media resolución y dos desenfoques: fino (contorno) y ancho (volumen).
        command.Blit(_source, _matte, _material, 0);
        command.SetGlobalVector(BlurTexelId, new Vector4(1f / _matte.width, 1f / _matte.height));
        command.Blit(_matte, _matteSoft, _material, 1);
        command.SetGlobalVector(BlurTexelId, new Vector4(4f / _matteSoft.width, 4f / _matteSoft.height));
        command.Blit(_matteSoft, _matteWide, _material, 1);

        command.SetGlobalTexture(SceneBlurId, _sceneBlur);
        command.SetGlobalTexture(SceneEnvId, _sceneEnv);
        command.SetGlobalTexture(MatteSoftId, _matteSoft);
        command.SetGlobalTexture(MatteWideId, _matteWide);
        command.Blit(_scene, output, _material, 2);
    }

    static void Ensure(ref RenderTexture rt, int width, int height, RenderTextureFormat format)
    {
        if (rt != null && rt.width == width && rt.height == height) return;
        if (rt != null) { rt.Release(); Destroy(rt); }
        rt = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        rt.Create();
    }
}
