using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menú del programa, solo en su ventana (no sale en la videollamada): el fondo, con una miniatura
/// por escena, y la cámara, con las cámaras de NVIDIA Broadcast y la persona de prueba.
///
///   Tab o el botón "Menú"   abrir / cerrar
///   Esc                     cerrar
///
/// Las miniaturas son Resources/Thumbnails/&lt;escena&gt;.png (Tools › Animated Background › Hacer
/// miniaturas de las escenas). También pinta el aviso con el nombre de la escena al cambiarla
/// (<see cref="Toast"/>). Se crea solo al arrancar, como <see cref="SceneSwitcher"/>.
/// </summary>
// _instance lo pone Install y lo quita OnDestroy.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class ControlMenu : MonoBehaviour
{
    const float ReferenceWidth = 960f, ReferenceHeight = 540f;
    const float ToastSeconds = 2.5f;
    const string OwnCameraName = "Fondo animado"; // nuestra cámara virtual: elegirla sería un bucle

    static readonly Color PanelColor = new(0.05f, 0.06f, 0.08f, 0.9f);
    static readonly Color ItemColor = new(0.22f, 0.24f, 0.28f, 1f);
    static readonly Color SelectedColor = new(0.33f, 0.62f, 1f, 1f);
    static readonly Color DimText = new(0.7f, 0.73f, 0.78f, 1f);

    static ControlMenu _instance;

    Font _font;
    GameObject _panel;
    RectTransform _cameraRow;
    Text _cameraStatus;
    Text _toastText;
    CanvasGroup _toastGroup;
    float _toastUntil;
    bool _busy;
    BroadcastCameras.Device[] _cameras;
    readonly List<Image> _sceneFrames = new();
    readonly List<(Image frame, BroadcastCameras.Device device)> _cameraButtons = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<ControlMenu>() != null) return;
        var go = new GameObject(nameof(ControlMenu));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<ControlMenu>();

        // El menú necesita sitio: la ventana se abre como mínimo a 960×540.
        if (!Application.isEditor && Screen.fullScreenMode == FullScreenMode.Windowed && Screen.width < ReferenceWidth)
            Screen.SetResolution((int)ReferenceWidth, (int)ReferenceHeight, FullScreenMode.Windowed);
    }

    /// <summary>Aviso de unos segundos abajo en la ventana (no se ve con el menú abierto).</summary>
    public static void Toast(string text)
    {
        if (_instance == null) return;
        _instance._toastText.text = text;
        _instance._toastUntil = Time.unscaledTime + ToastSeconds;
    }

    void Awake()
    {
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Build();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_instance == this) _instance = null;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => RefreshScenes();

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.tabKey.wasPressedThisFrame) SetOpen(!_panel.activeSelf);
            else if (keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
        }

        float alpha = _panel.activeSelf ? 0f : Mathf.Clamp01((_toastUntil - Time.unscaledTime) / 0.5f);
        _toastGroup.alpha = alpha;
        _toastGroup.gameObject.SetActive(alpha > 0f);
    }

    void SetOpen(bool open)
    {
        if (_panel.activeSelf == open) return;
        _panel.SetActive(open);
        if (!open) return;
        RefreshScenes();
        RefreshCameras();
    }

    // ---------- escenas ----------

    void RefreshScenes()
    {
        int current = SceneManager.GetActiveScene().buildIndex;
        for (int i = 0; i < _sceneFrames.Count; i++)
            _sceneFrames[i].color = i == current ? SelectedColor : ItemColor;
    }

    void PickScene(int buildIndex)
    {
        SceneSwitcher.Select(buildIndex);
        SetOpen(false);
    }

    // ---------- cámaras ----------

    void RefreshCameras()
    {
        if (_busy) return;
        _busy = true;
        _cameraStatus.text = "Buscando cámaras en NVIDIA Broadcast…";
        BroadcastCameras.List(cameras =>
        {
            _busy = false;
            if (this == null) return;
            _cameras = cameras;
            _cameraStatus.text = cameras == null
                ? "NVIDIA Broadcast no responde: ábrelo y vuelve a abrir el menú para elegir cámara."
                : "El recorte lo hace NVIDIA Broadcast con la cámara elegida.";
            RebuildCameraButtons();
            // Por si Broadcast aún no respondía al arrancar: se vuelve a poner el fondo verde.
            if (cameras != null && !PersonCompositor.UsingTestPerson)
                BroadcastGreenScreen.Apply(ok =>
                {
                    if (!ok && this != null) _cameraStatus.text = "NVIDIA Broadcast no ha aceptado el fondo verde.";
                });
        });
    }

    void RebuildCameraButtons()
    {
        foreach (Transform child in _cameraRow) Destroy(child.gameObject);
        _cameraButtons.Clear();

        if (_cameras != null)
            foreach (var device in _cameras)
            {
                if (device.name.Contains(OwnCameraName)) continue;
                var captured = device;
                _cameraButtons.Add((CameraButton(device.name, () => PickCamera(captured)), device));
            }
        _cameraButtons.Add((CameraButton("Persona de prueba", PickTestPerson), null));
        RefreshCameraSelection();
    }

    void RefreshCameraSelection()
    {
        bool test = PersonCompositor.UsingTestPerson;
        foreach (var (frame, device) in _cameraButtons)
            frame.color = (device == null ? test : !test && device.active) ? SelectedColor : ItemColor;
    }

    void PickTestPerson()
    {
        PersonCompositor.UseTestPerson(true);
        RefreshCameraSelection();
    }

    void PickCamera(BroadcastCameras.Device device)
    {
        if (_busy) return;
        if (device.active)
        {
            PersonCompositor.UseTestPerson(false);
            RefreshCameraSelection();
            return;
        }
        _busy = true;
        _cameraStatus.text = $"Cambiando a {device.name}…";
        BroadcastCameras.Activate(device, ok =>
        {
            _busy = false;
            if (this == null) return;
            if (ok)
            {
                foreach (var other in _cameras) other.active = other == device;
                PersonCompositor.UseTestPerson(false);
                _cameraStatus.text = "El recorte lo hace NVIDIA Broadcast con la cámara elegida.";
            }
            else _cameraStatus.text = $"NVIDIA Broadcast no ha podido cambiar a {device.name}.";
            RefreshCameraSelection();
        });
    }

    // ---------- construcción de la interfaz ----------

    void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        if (FindAnyObjectByType<EventSystem>() == null)
        {
            var events = new GameObject("EventSystem", typeof(EventSystem));
            events.transform.SetParent(transform, false);
            events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        // Botón para abrir el menú, arriba a la derecha.
        var open = Box("Abrir menú", transform, new Color(0f, 0f, 0f, 0.45f));
        Place(open, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(84f, 28f));
        Label(open, "Menú  (Tab)", 13, TextAnchor.MiddleCenter, Color.white);
        AddButton(open.gameObject, () => SetOpen(!_panel.activeSelf));

        // Aviso abajo.
        var toast = Box("Aviso", transform, new Color(0f, 0f, 0f, 0.6f));
        Place(toast, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(560f, 34f));
        _toastText = Label(toast, "", 16, TextAnchor.MiddleCenter, Color.white);
        _toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
        _toastGroup.blocksRaycasts = false;
        toast.gameObject.SetActive(false);

        // Panel del menú.
        var panel = Box("Menú", transform, PanelColor);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        panel.offsetMin = panel.offsetMax = Vector2.zero;
        _panel = panel.gameObject;

        Heading(panel, "Fondo", -14f);
        var grid = new GameObject("Escenas", typeof(RectTransform)).GetComponent<RectTransform>();
        grid.SetParent(panel, false);
        Place(grid, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(752f, 332f));
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(240f, 160f);
        layout.spacing = new Vector2(16f, 12f);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 3;
        layout.childAlignment = TextAnchor.UpperCenter;
        for (int i = 0; i < SceneSwitcher.SceneCount; i++) _sceneFrames.Add(SceneCell(grid, i));

        Heading(panel, "Cámara", -392f);
        _cameraRow = new GameObject("Cámaras", typeof(RectTransform)).GetComponent<RectTransform>();
        _cameraRow.SetParent(panel, false);
        Place(_cameraRow, new Vector2(0.5f, 1f), new Vector2(0f, -422f), new Vector2(920f, 34f));
        var row = _cameraRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 10f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        var status = new GameObject("Estado", typeof(RectTransform)).GetComponent<RectTransform>();
        status.SetParent(panel, false);
        Place(status, new Vector2(0.5f, 1f), new Vector2(0f, -464f), new Vector2(920f, 22f));
        _cameraStatus = Label(status, "", 13, TextAnchor.MiddleCenter, DimText);

        var footer = new GameObject("Teclas", typeof(RectTransform)).GetComponent<RectTransform>();
        footer.SetParent(panel, false);
        Place(footer, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(920f, 22f));
        Label(footer, "Tab / Esc  cerrar        ← →  cambiar de fondo        P  ocultar o mostrar la persona",
            12, TextAnchor.MiddleCenter, DimText);

        _panel.SetActive(false);
    }

    Image SceneCell(Transform parent, int buildIndex)
    {
        var cell = Box(SceneSwitcher.SceneName(buildIndex), parent, ItemColor);
        AddButton(cell.gameObject, () => PickScene(buildIndex));

        var picture = new GameObject("Miniatura", typeof(RectTransform)).GetComponent<RectTransform>();
        picture.SetParent(cell, false);
        picture.anchorMin = new Vector2(0f, 1f);
        picture.anchorMax = new Vector2(1f, 1f);
        picture.pivot = new Vector2(0.5f, 1f);
        picture.offsetMin = new Vector2(3f, -135f);
        picture.offsetMax = new Vector2(-3f, -3f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = Resources.Load<Texture2D>("Thumbnails/" + SceneSwitcher.SceneName(buildIndex));
        if (image.texture == null) image.color = new Color(0.12f, 0.13f, 0.15f, 1f);

        var caption = new GameObject("Nombre", typeof(RectTransform)).GetComponent<RectTransform>();
        caption.SetParent(cell, false);
        caption.anchorMin = Vector2.zero;
        caption.anchorMax = new Vector2(1f, 0f);
        caption.pivot = new Vector2(0.5f, 0f);
        caption.offsetMin = Vector2.zero;
        caption.offsetMax = new Vector2(0f, 25f);
        Label(caption, SceneSwitcher.DisplayName(buildIndex), 14, TextAnchor.MiddleCenter, Color.white);
        return cell.GetComponent<Image>();
    }

    Image CameraButton(string text, UnityEngine.Events.UnityAction onClick)
    {
        var box = Box(text, _cameraRow, ItemColor);
        AddButton(box.gameObject, onClick);
        var label = Label(box, text, 14, TextAnchor.MiddleCenter, Color.white);
        box.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Max(120f, label.preferredWidth + 32f);
        return box.GetComponent<Image>();
    }

    void Heading(RectTransform parent, string text, float y)
    {
        var rect = new GameObject(text, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(752f, 26f));
        var label = Label(rect, text, 19, TextAnchor.MiddleLeft, Color.white);
        label.fontStyle = FontStyle.Bold;
    }

    static RectTransform Box(string name, Transform parent, Color color)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.AddComponent<Image>().color = color;
        return rect;
    }

    // Ancla y pivota en el mismo punto del padre, con ese desplazamiento y tamaño.
    static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    Text Label(RectTransform parent, string text, int size, TextAnchor alignment, Color color)
    {
        var rect = new GameObject("Texto", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(6f, 0f);
        rect.offsetMax = new Vector2(-6f, 0f);
        var label = rect.gameObject.AddComponent<Text>();
        label.font = _font;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    // El color del recuadro dice si está elegido; al pasar el ratón se aclara un poco.
    static void AddButton(GameObject target, UnityEngine.Events.UnityAction onClick)
    {
        var button = target.AddComponent<Button>();
        var colors = button.colors;
        colors.normalColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        colors.highlightedColor = Color.white;
        colors.selectedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(onClick);
    }
}
