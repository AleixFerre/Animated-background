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
///   Tab o el botón "Menu"   abrir / cerrar
///   Esc                     cerrar
///
/// Las miniaturas son Resources/Thumbnails/&lt;escena&gt;.png (Tools › Animated Background › Hacer
/// miniaturas de las escenas). También pinta el aviso con el nombre de la escena al cambiarla
/// (<see cref="Toast"/>). Se crea solo al arrancar, como <see cref="SceneSwitcher"/>.
///
/// Sigue la marca Vivistage (la misma que la página de itch.io): fuente Inter
/// (Resources/Fonts, licencia OFL), el nombre "Vivistage" como SVG
/// (Resources/VivistageWordmark.svg, los contornos de las letras de la fuente Stardom; la fuente no va
/// en el proyecto porque su licencia no lo permite),
/// fondos #14161B / #1E2027, texto #E8E6E3 (todo el texto, siempre claro) y menta aurora #8FF0C8
/// solo para títulos y acentos: la marca, los encabezados, lo elegido, el resalte al pasar el ratón
/// y la raya de los avisos. Los textos que se ven están en inglés.
/// </summary>
// _instance lo pone Install y lo quita OnDestroy.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class ControlMenu : MonoBehaviour
{
    const float ReferenceWidth = 960f, ReferenceHeight = 540f;
    const float MinWindowWidth = 1280f, MinWindowHeight = 720f;
    const float ToastSeconds = 2.5f;
    const string OwnCameraName = "Fondo animado"; // nuestra cámara virtual: elegirla sería un bucle

    // Colores de la marca.
    static readonly Color Background = new Color32(0x14, 0x16, 0x1B, 0xFF);
    static readonly Color Surface = new Color32(0x1E, 0x20, 0x27, 0xFF);
    static readonly Color Accent = new Color32(0x8F, 0xF0, 0xC8, 0xFF); // menta aurora
    static readonly Color TextColor = new Color32(0xE8, 0xE6, 0xE3, 0xFF);
    static readonly Color PanelColor = new(Background.r, Background.g, Background.b, 0.94f);
    static readonly Color FloatingColor = new(Background.r, Background.g, Background.b, 0.85f); // botón y aviso

    static ControlMenu _instance;

    Font _font, _fontStrong;
    GameObject _panel;
    GameObject _openButton;
    RectTransform _cameraRow;
    RectTransform _toastBox;
    Text _cameraStatus;
    Text _toastText;
    CanvasGroup _toastGroup;
    float _toastUntil;
    bool _busy;
    BroadcastCameras.Device[] _cameras;
    readonly List<(Image frame, Text label)> _sceneCells = new();
    readonly List<(Image frame, Text label, BroadcastCameras.Device device)> _cameraButtons = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<ControlMenu>() != null) return;
        var go = new GameObject(nameof(ControlMenu));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<ControlMenu>();

        // La ventana se abre como mínimo a 1280×720 (16:9), sin pasar del 90 % de la pantalla.
        if (!Application.isEditor && Screen.fullScreenMode == FullScreenMode.Windowed)
        {
            var display = Screen.currentResolution;
            float fit = Mathf.Min(1f, 0.9f * display.width / MinWindowWidth, 0.9f * display.height / MinWindowHeight);
            int width = Mathf.RoundToInt(MinWindowWidth * fit), height = Mathf.RoundToInt(MinWindowHeight * fit);
            if (Screen.width < width || Screen.height < height)
                Screen.SetResolution(width, height, FullScreenMode.Windowed);
        }
    }

    /// <summary>Aviso de unos segundos abajo en la ventana (no se ve con el menú abierto). Admite rich text.</summary>
    public static void Toast(string text)
    {
        if (_instance == null) return;
        _instance._toastText.text = text;
        _instance._toastBox.sizeDelta = new Vector2(
            Mathf.Clamp(_instance._toastText.preferredWidth + 48f, 280f, ReferenceWidth - 40f), _instance._toastBox.sizeDelta.y);
        _instance._toastUntil = Time.unscaledTime + ToastSeconds;
    }

    /// <summary>Una tecla en negrita para los avisos y la línea de teclas (el texto va siempre en blanco).</summary>
    public static string KeyHint(string key) => $"<b>{key}</b>";

    void Awake()
    {
        var builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _font = Resources.Load<Font>("Fonts/Inter-Regular");
        _fontStrong = Resources.Load<Font>("Fonts/Inter-SemiBold");
        if (_font == null) _font = builtin;
        if (_fontStrong == null) _fontStrong = _font;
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
        _openButton.SetActive(!open); // con el menú abierto queda tapado y no se puede pulsar
        if (!open) return;
        RefreshScenes();
        RefreshCameras();
    }

    // Lo elegido va en menta con el texto oscuro (el claro no se lee sobre menta).
    static void Paint(Image frame, Text label, bool selected)
    {
        frame.color = selected ? Accent : Surface;
        label.color = selected ? Background : TextColor;
    }

    // ---------- escenas ----------

    void RefreshScenes()
    {
        int current = SceneManager.GetActiveScene().buildIndex;
        for (int i = 0; i < _sceneCells.Count; i++)
            Paint(_sceneCells[i].frame, _sceneCells[i].label, i == current);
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
        _cameraStatus.text = "Looking for cameras in NVIDIA Broadcast…";
        BroadcastCameras.List(cameras =>
        {
            _busy = false;
            if (this == null) return;
            _cameras = cameras;
            _cameraStatus.text = cameras == null
                ? "NVIDIA Broadcast isn't responding. Open it, then reopen this menu to pick a camera."
                : "NVIDIA Broadcast cuts you out of the selected camera.";
            RebuildCameraButtons();
            // Por si Broadcast aún no respondía al arrancar: se vuelve a poner el fondo verde.
            if (cameras != null && !PersonCompositor.UsingTestPerson)
                BroadcastGreenScreen.Apply(ok =>
                {
                    if (!ok && this != null) _cameraStatus.text = "NVIDIA Broadcast didn't accept the green background.";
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
                var (frame, label) = CameraButton(device.name, () => PickCamera(captured));
                _cameraButtons.Add((frame, label, device));
            }
        var (testFrame, testLabel) = CameraButton("Test person", PickTestPerson);
        _cameraButtons.Add((testFrame, testLabel, null));
        RefreshCameraSelection();
    }

    void RefreshCameraSelection()
    {
        bool test = PersonCompositor.UsingTestPerson;
        foreach (var (frame, label, device) in _cameraButtons)
            Paint(frame, label, device == null ? test : !test && device.active);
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
        _cameraStatus.text = $"Switching to {device.name}…";
        BroadcastCameras.Activate(device, ok =>
        {
            _busy = false;
            if (this == null) return;
            if (ok)
            {
                foreach (var other in _cameras) other.active = other == device;
                PersonCompositor.UseTestPerson(false);
                _cameraStatus.text = "NVIDIA Broadcast cuts you out of the selected camera.";
            }
            else _cameraStatus.text = $"NVIDIA Broadcast couldn't switch to {device.name}.";
            RefreshCameraSelection();
        });
    }

    // ---------- construcción de la interfaz ----------

    // Medidas en píxeles de la resolución de referencia (960×540).
    const float ContentWidth = 704f;          // 3 miniaturas de 224 + 2 huecos de 16
    const float CellWidth = 224f, CellHeight = 150f, CaptionHeight = 25f;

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

        // Botón para abrir el menú, arriba a la derecha, con una raya menta a la izquierda.
        var open = Box("Abrir menú", transform, FloatingColor);
        var openLabel = Label(open, "Menu  " + KeyHint("Tab"), 13, TextAnchor.MiddleCenter, TextColor);
        Place(open, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(openLabel.preferredWidth + 30f, 28f));
        AccentBar(open);
        AddButton(open.gameObject, () => SetOpen(true));
        _openButton = open.gameObject;

        // Aviso abajo (el ancho se ajusta al texto en Toast).
        _toastBox = Box("Aviso", transform, FloatingColor);
        Place(_toastBox, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(560f, 34f));
        AccentBar(_toastBox);
        _toastText = Label(_toastBox, "", 15, TextAnchor.MiddleCenter, TextColor);
        _toastGroup = _toastBox.gameObject.AddComponent<CanvasGroup>();
        _toastGroup.blocksRaycasts = false;
        _toastBox.gameObject.SetActive(false);

        // Panel del menú.
        var panel = Box("Menú", transform, PanelColor);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.one;
        panel.offsetMin = panel.offsetMax = Vector2.zero;
        _panel = panel.gameObject;

        // Marca arriba, alineada con el contenido.
        var brand = new GameObject("Marca", typeof(RectTransform)).GetComponent<RectTransform>();
        brand.SetParent(panel, false);
        Place(brand, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(ContentWidth, 28f));
        Wordmark(brand);

        Heading(panel, "Scene", -44f);
        var grid = new GameObject("Escenas", typeof(RectTransform)).GetComponent<RectTransform>();
        grid.SetParent(panel, false);
        Place(grid, new Vector2(0.5f, 1f), new Vector2(0f, -72f), new Vector2(ContentWidth, 2f * CellHeight + 12f));
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(CellWidth, CellHeight);
        layout.spacing = new Vector2(16f, 12f);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 3;
        layout.childAlignment = TextAnchor.UpperCenter;
        for (int i = 0; i < SceneSwitcher.SceneCount; i++) _sceneCells.Add(SceneCell(grid, i));

        Heading(panel, "Camera", -396f);
        _cameraRow = new GameObject("Cámaras", typeof(RectTransform)).GetComponent<RectTransform>();
        _cameraRow.SetParent(panel, false);
        Place(_cameraRow, new Vector2(0.5f, 1f), new Vector2(0f, -426f), new Vector2(920f, 34f));
        var row = _cameraRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 10f;
        row.childAlignment = TextAnchor.MiddleCenter;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        var status = new GameObject("Estado", typeof(RectTransform)).GetComponent<RectTransform>();
        status.SetParent(panel, false);
        Place(status, new Vector2(0.5f, 1f), new Vector2(0f, -466f), new Vector2(920f, 22f));
        _cameraStatus = Label(status, "", 13, TextAnchor.MiddleCenter, TextColor);

        var footer = new GameObject("Teclas", typeof(RectTransform)).GetComponent<RectTransform>();
        footer.SetParent(panel, false);
        Place(footer, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(920f, 22f));
        Label(footer, $"{KeyHint("Tab")} / {KeyHint("Esc")}  close        {KeyHint("← →")}  change scene        {KeyHint("P")}  show or hide the person",
            12, TextAnchor.MiddleCenter, TextColor);

        _panel.SetActive(false);
    }

    // El nombre "Vivistage" es un SVG (solo los contornos de las letras, sin la fuente). Unity lo
    // convierte al importarlo en un sprite con antialiasing (un sprite vectorial saldría con dientes
    // de sierra en un Canvas sin MSAA). Mide lo que medía el texto a 22 puntos: 22 unidades del menú
    // de alto de tinta, con la tinta donde quedaba. Si faltara, se escribe con Inter.
    const float WordmarkInkHeight = 22f;
    static readonly Vector2 WordmarkInkTopLeft = new(0f, -4.75f);

    void Wordmark(RectTransform brand)
    {
        var sprite = Resources.Load<Sprite>("VivistageWordmark");
        if (sprite == null)
        {
            var fallback = Label(brand, "Vivistage", 22, TextAnchor.MiddleLeft, Accent, strong: true);
            fallback.rectTransform.offsetMin = fallback.rectTransform.offsetMax = Vector2.zero;
            return;
        }

        var rect = new GameObject("Vivistage", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(brand, false);
        float aspect = sprite.rect.width / sprite.rect.height;
        Place(rect, new Vector2(0f, 1f), WordmarkInkTopLeft, new Vector2(WordmarkInkHeight * aspect, WordmarkInkHeight));
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    (Image frame, Text label) SceneCell(Transform parent, int buildIndex)
    {
        var cell = Box(SceneSwitcher.SceneName(buildIndex), parent, Surface);
        AddButton(cell.gameObject, () => PickScene(buildIndex));

        var picture = new GameObject("Miniatura", typeof(RectTransform)).GetComponent<RectTransform>();
        picture.SetParent(cell, false);
        picture.anchorMin = Vector2.zero;
        picture.anchorMax = Vector2.one;
        picture.offsetMin = new Vector2(3f, CaptionHeight);
        picture.offsetMax = new Vector2(-3f, -3f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = Resources.Load<Texture2D>("Thumbnails/" + SceneSwitcher.SceneName(buildIndex));
        if (image.texture == null) image.color = Background;

        var caption = new GameObject("Nombre", typeof(RectTransform)).GetComponent<RectTransform>();
        caption.SetParent(cell, false);
        caption.anchorMin = Vector2.zero;
        caption.anchorMax = new Vector2(1f, 0f);
        caption.pivot = new Vector2(0.5f, 0f);
        caption.offsetMin = Vector2.zero;
        caption.offsetMax = new Vector2(0f, CaptionHeight);
        var label = Label(caption, SceneSwitcher.DisplayName(buildIndex), 13, TextAnchor.MiddleCenter, TextColor, strong: true);
        return (cell.GetComponent<Image>(), label);
    }

    (Image frame, Text label) CameraButton(string text, UnityEngine.Events.UnityAction onClick)
    {
        var box = Box(text, _cameraRow, Surface);
        AddButton(box.gameObject, onClick);
        var label = Label(box, text, 13, TextAnchor.MiddleCenter, TextColor);
        box.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Max(120f, label.preferredWidth + 32f);
        return (box.GetComponent<Image>(), label);
    }

    void Heading(RectTransform parent, string text, float y)
    {
        var rect = new GameObject(text, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(ContentWidth, 24f));
        var label = Label(rect, text.ToUpperInvariant(), 12, TextAnchor.MiddleLeft, Accent, strong: true);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
    }

    // Raya menta fina en el borde izquierdo de un recuadro.
    static void AccentBar(RectTransform parent)
    {
        var bar = new GameObject("Acento", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(parent, false);
        bar.anchorMin = Vector2.zero;
        bar.anchorMax = new Vector2(0f, 1f);
        bar.pivot = new Vector2(0f, 0.5f);
        bar.offsetMin = Vector2.zero;
        bar.offsetMax = new Vector2(3f, 0f);
        var image = bar.gameObject.AddComponent<Image>();
        image.color = Accent;
        image.raycastTarget = false;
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

    Text Label(RectTransform parent, string text, int size, TextAnchor alignment, Color color, bool strong = false)
    {
        var rect = new GameObject("Texto", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(6f, 0f);
        rect.offsetMax = new Vector2(-6f, 0f);
        var label = rect.gameObject.AddComponent<Text>();
        label.font = strong ? _fontStrong : _font;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        label.supportRichText = true;
        label.text = text;
        return label;
    }

    // El color del recuadro dice si está elegido. Al pasar el ratón se ilumina con una capa menta
    // casi transparente (teñir el recuadro lo oscurecería, y la menta tiene que verse tal cual).
    static void AddButton(GameObject target, UnityEngine.Events.UnityAction onClick)
    {
        var hover = new GameObject("Resalte", typeof(RectTransform)).GetComponent<RectTransform>();
        hover.SetParent(target.transform, false);
        hover.SetAsFirstSibling();
        hover.anchorMin = Vector2.zero;
        hover.anchorMax = Vector2.one;
        hover.offsetMin = hover.offsetMax = Vector2.zero;
        var overlay = hover.gameObject.AddComponent<Image>();
        overlay.color = Accent;
        overlay.raycastTarget = false;

        var button = target.AddComponent<Button>();
        button.targetGraphic = overlay;
        var colors = button.colors;
        colors.normalColor = new Color(1f, 1f, 1f, 0f);
        colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.26f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(onClick);
    }
}
