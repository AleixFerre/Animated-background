using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menú del programa, solo en su ventana (no sale en la videollamada): el fondo, con una miniatura
/// por escena (tres pestañas: los fondos de Matte Studio, "Mis escenas", las del editor,
/// <see cref="MyScenes"/>, y "Comunidad", las bajadas del Workshop, <see cref="CommunityScenes"/>; el Workshop
/// y publicar están en ControlMenu.Workshop.cs), y la cámara, con las webcams del ordenador y la persona de prueba. Abajo, qué
/// hace la X de la ventana (minimizar o salir, <see cref="CloseToBackground"/>) y arriba a la
/// derecha, "Salir", que cierra Matte Studio de verdad.
///
///   Tab o el botón "Menu"   abrir / cerrar
///   Esc                     cerrar
///
/// Las miniaturas son Resources/Thumbnails/&lt;escena&gt;.png (Tools › Animated Background › Hacer
/// miniaturas de las escenas). También pinta el aviso con el nombre de la escena al cambiarla
/// (<see cref="Toast"/>). Se crea solo al arrancar, como <see cref="SceneSwitcher"/>.
///
/// Sigue la marca Matte Studio (la misma que la página de itch.io): fuente Inter
/// (Resources/Fonts, licencia OFL), el nombre "Matte Studio" como SVG
/// (Resources/MatteStudioWordmark.svg, los contornos de las letras de la fuente Stardom; la fuente no va
/// en el proyecto porque su licencia no lo permite),
/// fondos #14161B / #1E2027, texto #E8E6E3 (todo el texto, siempre claro) y menta aurora #8FF0C8
/// solo para títulos y acentos: la marca, los encabezados, lo elegido, el resalte al pasar el ratón
/// y la raya de los avisos. Los textos salen traducidos de la tabla "UI" (<see cref="UiText"/>); arriba
/// a la derecha se elige el idioma. Inter no tiene letras chinas: las pone Noto Sans SC, su fuente de
/// reserva (Resources/Fonts).
/// </summary>
// _instance lo pone Install y lo quita OnDestroy.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed partial class ControlMenu : MonoBehaviour
{
    const float ReferenceWidth = 960f, ReferenceHeight = 540f;
    const float MinWindowWidth = 1280f, MinWindowHeight = 720f;
    const float ToastSeconds = 2.5f;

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
    RectTransform _openBox;
    RectTransform _quitBox;
    RectTransform _editorBox;
    GameObject _officialGrid, _mineScroll;
    RectTransform _mineContent;
    // La pestaña de escenas: los fondos de Matte Studio, "Mis escenas" o "Comunidad".
    const int OfficialTab = 0, MineTab = 1, CommunityTab = 2;
    int _tab;
    RectTransform _cameraRow;
    RectTransform _toastBox;
    Text _cameraStatus;
    Text _toastText;
    CanvasGroup _toastGroup;
    float _toastUntil;
    string[] _cameras = Array.Empty<string>();
    readonly List<(Image frame, Text label)> _sceneCells = new();
    readonly List<(Image frame, Text label, string id)> _mineCells = new();
    readonly List<(Image frame, Text label, int tab)> _tabButtons = new();
    // Miniaturas de "Mis escenas", leídas del disco: se vuelven a leer si el archivo cambia.
    readonly Dictionary<string, (DateTime stamp, Texture2D texture)> _mineThumbnails = new();
    readonly List<(Image frame, Text label, string name)> _cameraButtons = new(); // name null: persona de prueba
    readonly List<(Image frame, Text label, Locale locale)> _languageButtons = new();
    readonly List<(Image frame, Text label, bool minimize)> _closeButtons = new();
    // Botones cuyo ancho sigue a su texto, que cambia con el idioma.
    readonly List<(LayoutElement box, Text label)> _fitted = new();
    // Textos que se vuelven a escribir al cambiar de idioma.
    readonly List<(Text label, Func<string> text)> _texts = new();
    // Lo que dice la línea de estado de las cámaras, para traducirla otra vez si cambia el idioma.
    string _statusKey;
    object _statusArg;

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

    /// <summary>El menú está abierto (tapa la ventana).</summary>
    public static bool IsOpen => _instance != null && _instance._panel.activeSelf;

    /// <summary>Se está escribiendo en un campo de texto: las teclas son letras, no atajos.</summary>
    public static bool Typing =>
        EventSystem.current != null && EventSystem.current.currentSelectedGameObject is GameObject selected &&
        selected.TryGetComponent<InputField>(out var field) && field.isFocused;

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
        RefreshOpenButton(); // la primera escena ya se cargó: no llega a OnSceneLoaded
        SceneManager.sceneLoaded += OnSceneLoaded;
        MyScenes.Changed += OnMyScenesChanged;
        CommunityScenes.Changed += OnCommunityChanged;
        Workshop.SessionChanged += OnSessionChanged;
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLanguageChanged;
    }

    void OnMyScenesChanged()
    {
        if (_panel.activeSelf) RebuildMine();
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        MyScenes.Changed -= OnMyScenesChanged;
        CommunityScenes.Changed -= OnCommunityChanged;
        Workshop.SessionChanged -= OnSessionChanged;
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLanguageChanged;
        foreach (var (_, texture) in _mineThumbnails.Values) Destroy(texture);
        DestroyWorkshop();
        if (_instance == this) _instance = null;
    }

    // ---------- idioma ----------

    void OnLanguageChanged(Locale locale)
    {
        foreach (var (label, text) in _texts) label.text = text();
        FitToText(_openBox);
        FitToText(_quitBox);
        FitEditorButton();
        foreach (var (box, label) in _fitted) box.preferredWidth = label.preferredWidth + 24f;
        SetStatus(_statusKey, _statusArg);
        RebuildCameraButtons();
        if (_panel.activeSelf) RebuildMine();
        if (_panel.activeSelf) RebuildCommunity();
        WorkshopLanguageChanged();
        RefreshLanguages();
        _toastUntil = 0f; // un aviso que quedara a medias estaría en el idioma de antes
    }

    // Escribe el texto ahora y otra vez cada vez que cambie el idioma.
    Text Localized(Text label, Func<string> text)
    {
        label.text = text();
        _texts.Add((label, text));
        return label;
    }

    void RefreshLanguages()
    {
        var current = UiText.Current;
        foreach (var (frame, label, locale) in _languageButtons) Paint(frame, label, locale == current);
    }

    void SetStatus(string key, object arg = null)
    {
        _statusKey = key;
        _statusArg = arg;
        _cameraStatus.text = key == null ? "" : arg == null ? UiText.Get(key) : UiText.Get(key, arg);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshScenes();
        RefreshOpenButton();
    }

    // El botón de la esquina, solo con el menú cerrado (abierto queda tapado y no se puede pulsar) y fuera del
    // editor de escenas, que lleva su propia barra arriba con "Salir" (el menú sigue abriéndose con Tab).
    void RefreshOpenButton() => _openButton.SetActive(!_panel.activeSelf && !SceneSwitcher.InEditor);

    void Update()
    {
        if (OpenedFiles.Any && _panel.activeSelf) SetOpen(false); // se abre el editor para importarlo

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.tabKey.wasPressedThisFrame && !Typing) SetOpen(!_panel.activeSelf);
            else if (keyboard.escapeKey.wasPressedThisFrame && !Typing && !CloseWorkshopLayer()) SetOpen(false);
        }

        float alpha = _panel.activeSelf ? 0f : Mathf.Clamp01((_toastUntil - Time.unscaledTime) / 0.5f);
        _toastGroup.alpha = alpha;
        _toastGroup.gameObject.SetActive(alpha > 0f);
    }

    void SetOpen(bool open)
    {
        if (_panel.activeSelf == open) return;
        _panel.SetActive(open);
        RefreshOpenButton();
        if (!open)
        {
            CloseWorkshop();
            return;
        }
        // Se abre en la pestaña de la escena que se está viendo.
        if (SceneSwitcher.InEditor) _tab = MineTab;
        else if (SceneSwitcher.PlayingUserScene) _tab = CommunityScenes.IsCommunityId(SceneSwitcher.UserScene) ? CommunityTab : MineTab;
        else if (SceneManager.GetActiveScene().buildIndex < SceneSwitcher.SceneCount && _tab != CommunityTab) _tab = OfficialTab;
        RebuildMine();
        RebuildCommunity();
        ShowTab(_tab);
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
        string mine = SceneSwitcher.PlayingUserScene || SceneSwitcher.InEditor ? SceneSwitcher.UserScene : null;
        foreach (var (frame, label, id) in _mineCells) Paint(frame, label, id != null && id == mine);
        foreach (var (frame, label, id) in _communityCells) Paint(frame, label, id != null && id == mine);
        foreach (var (frame, label, tab) in _tabButtons) Paint(frame, label, tab == _tab);
    }

    void ShowTab(int tab)
    {
        _tab = tab;
        _officialGrid.SetActive(tab == OfficialTab);
        _mineScroll.SetActive(tab == MineTab);
        _communityScroll.SetActive(tab == CommunityTab);
        RefreshScenes();
        if (tab == CommunityTab) SyncCommunity();
    }

    void OpenEditor(string userScene = null)
    {
        SetOpen(false);
        SceneSwitcher.OpenEditor(userScene);
    }

    void NewScene()
    {
        try
        {
            OpenEditor(MyScenes.Create(null, new SceneDoc()));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"ControlMenu: no se pudo crear la escena: {e.Message}");
            Toast(UiText.Get("matte.write_failed"));
        }
    }

    void PickMine(string id)
    {
        SceneSwitcher.PlayUserScene(id);
        SetOpen(false);
    }

    // Las celdas de "Mis escenas": la de "Nueva escena" y una por escena, con su miniatura del disco.
    void RebuildMine()
    {
        foreach (Transform child in _mineContent) Destroy(child.gameObject);
        _mineCells.Clear();
        NewSceneCell();
        var used = new HashSet<string>();
        foreach (var entry in MyScenes.All)
        {
            used.Add(entry.id);
            _mineCells.Add(MineCell(entry));
        }
        foreach (var id in new List<string>(_mineThumbnails.Keys))
        {
            if (used.Contains(id)) continue;
            Destroy(_mineThumbnails[id].texture);
            _mineThumbnails.Remove(id);
        }
        RefreshScenes();
    }

    Texture2D MineThumbnail(string id)
    {
        string path = MyScenes.ThumbnailPath(id);
        if (!System.IO.File.Exists(path)) return null;
        var stamp = System.IO.File.GetLastWriteTimeUtc(path);
        if (_mineThumbnails.TryGetValue(id, out var cached))
        {
            if (cached.stamp == stamp) return cached.texture;
            Destroy(cached.texture);
            _mineThumbnails.Remove(id);
        }
        try
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Mis escenas: " + id };
            if (!texture.LoadImage(System.IO.File.ReadAllBytes(path), true))
            {
                Destroy(texture);
                return null;
            }
            _mineThumbnails[id] = (stamp, texture);
            return texture;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    void PickScene(int buildIndex)
    {
        SceneSwitcher.Select(buildIndex);
        SetOpen(false);
    }

    // ---------- cámaras ----------

    // Las webcams del ordenador (las da Unity al momento) y la persona de prueba.
    void RefreshCameras()
    {
        _cameras = PersonCompositor.Cameras();
        RefreshCameraStatus();
        RebuildCameraButtons();
    }

    void RefreshCameraStatus()
    {
        if (_cameras.Length == 0) SetStatus("camera.none");
        else if (PersonCompositor.CameraFailed && !PersonCompositor.UsingTestPerson) SetStatus("camera.open_failed", PersonCompositor.CameraName);
        else SetStatus("camera.ready");
    }

    void RebuildCameraButtons()
    {
        foreach (Transform child in _cameraRow) Destroy(child.gameObject);
        _cameraButtons.Clear();

        foreach (var name in _cameras)
        {
            var captured = name;
            var (frame, label) = CameraButton(name, () => PickCamera(captured));
            _cameraButtons.Add((frame, label, name));
        }
        var (testFrame, testLabel) = CameraButton(UiText.Get("camera.test_person"), PickTestPerson);
        _cameraButtons.Add((testFrame, testLabel, null));
        RefreshCameraSelection();
    }

    void RefreshCameraSelection()
    {
        bool test = PersonCompositor.UsingTestPerson;
        string current = PersonCompositor.CameraName;
        foreach (var (frame, label, name) in _cameraButtons)
            Paint(frame, label, name == null ? test : !test && name == current);
    }

    void PickTestPerson()
    {
        PersonCompositor.UseTestPerson(true);
        RefreshCameraStatus();
        RefreshCameraSelection();
    }

    void PickCamera(string name)
    {
        PersonCompositor.UseCamera(name);
        RefreshCameraStatus();
        RefreshCameraSelection();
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
        _openBox = open;
        Localized(Label(open, "", 13, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("menu.open") + "  " + KeyHint("Tab"));
        Place(open, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(0f, 28f));
        FitToText(open);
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

        // "Salir" en el sitio del botón "Menú" (que con el menú abierto no se ve): cierra Matte Studio
        // aunque la X solo minimice.
        _quitBox = Box("Salir", panel, Surface);
        Localized(Label(_quitBox, "", 13, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("app.quit"));
        Place(_quitBox, new Vector2(1f, 1f), new Vector2(-10f, -10f), new Vector2(0f, 28f));
        FitToText(_quitBox);
        AccentBar(_quitBox);
        AddButton(_quitBox.gameObject, CloseToBackground.Quit);

        // Marca arriba, alineada con el contenido.
        var brand = new GameObject("Marca", typeof(RectTransform)).GetComponent<RectTransform>();
        brand.SetParent(panel, false);
        Place(brand, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(ContentWidth, 28f));
        Wordmark(brand);
        LanguageButtons(brand);

        SceneTabs(panel);
        // Editor de escenas, a la derecha del encabezado de las escenas.
        _editorBox = Box("Editor de escenas", panel, Surface);
        Localized(Label(_editorBox, "", 12, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("menu.scene_editor"));
        Place(_editorBox, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(0f, 24f));
        FitEditorButton();
        AddButton(_editorBox.gameObject, () => OpenEditor());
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
        _officialGrid = grid.gameObject;
        MineGrid(panel);
        CommunityGrid(panel);
        ShowTab(OfficialTab);

        Heading(panel, "Cámara", () => UiText.Get("heading.camera"), -396f);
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
        Localized(Label(footer, "", 12, TextAnchor.MiddleRight, TextColor), () =>
            $"{KeyHint("Tab")} / {KeyHint("Esc")}  {UiText.Get("keys.close")}        " +
            $"{KeyHint("← →")}  {UiText.Get("keys.change_scene")}        {KeyHint("P")}  {UiText.Get("keys.toggle_person")}");
        CloseSetting(footer);

        _panel.SetActive(false);
    }

    // "ESCENA  [Matte Studio] [Mis escenas]": el encabezado y las dos pestañas de fondos.
    void SceneTabs(RectTransform panel)
    {
        var row = new GameObject("Escena", typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(panel, false);
        Place(row, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(ContentWidth, 24f));
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 6f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        var heading = Localized(Label(row, "", 12, TextAnchor.MiddleLeft, Accent, strong: true),
            () => UiText.Get("heading.scene").ToUpperInvariant());
        var headingBox = heading.gameObject.AddComponent<LayoutElement>();
        headingBox.preferredWidth = heading.preferredWidth + 24f;
        _fitted.Add((headingBox, heading));

        foreach (int tab in new[] { OfficialTab, MineTab, CommunityTab })
        {
            var box = Box(tab switch { MineTab => "Mis escenas", CommunityTab => "Comunidad", _ => "Matte Studio" }, row, Surface);
            AddButton(box.gameObject, () => ShowTab(tab));
            var label = Localized(Label(box, "", 12, TextAnchor.MiddleCenter, TextColor), () => tab switch
            {
                MineTab => UiText.Get("menu.my_scenes"),
                CommunityTab => UiText.Get("menu.community"),
                _ => "Matte Studio",
            });
            var element = box.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = label.preferredWidth + 24f;
            _fitted.Add((element, label));
            _tabButtons.Add((box.GetComponent<Image>(), label, tab));
        }
    }

    // "Mis escenas": la misma rejilla que los fondos, pero pueden ser muchas y se desplaza con la rueda.
    void MineGrid(RectTransform panel)
    {
        (_mineScroll, _mineContent) = ScrollGrid(panel, "Mis escenas", new Vector2(0f, -72f), new Vector2(ContentWidth, 2f * CellHeight + 12f));
    }

    // Una rejilla de celdas como las de los fondos (3 columnas) que se desplaza con la rueda. Devuelve la vista y
    // el contenido, donde van las celdas.
    static (GameObject view, RectTransform content) ScrollGrid(RectTransform parent, string name, Vector2 position, Vector2 size)
    {
        var view = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        view.SetParent(parent, false);
        Place(view, new Vector2(0.5f, 1f), position, size);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // para recibir la rueda

        var content = new GameObject("Contenido", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var layout = content.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(CellWidth, CellHeight);
        layout.spacing = new Vector2(16f, 12f);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 3;
        layout.childAlignment = TextAnchor.UpperLeft;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        return (view.gameObject, content);
    }

    void NewSceneCell()
    {
        var cell = Box("Nueva escena", _mineContent, Surface);
        AddButton(cell.gameObject, NewScene);
        var plus = new GameObject("Más", typeof(RectTransform)).GetComponent<RectTransform>();
        plus.SetParent(cell, false);
        plus.anchorMin = Vector2.zero;
        plus.anchorMax = Vector2.one;
        plus.offsetMin = new Vector2(3f, CaptionHeight);
        plus.offsetMax = new Vector2(-3f, -3f);
        Label(plus, "+", 44, TextAnchor.MiddleCenter, Accent);
        Caption(cell, UiText.Get("menu.new_scene"));
    }

    (Image frame, Text label, string id) MineCell(MyScenes.Entry entry)
    {
        string id = entry.id;
        var cell = Box(entry.title, _mineContent, Surface);
        AddButton(cell.gameObject, () => PickMine(id));
        var image = Picture(cell);
        image.texture = MineThumbnail(id);
        if (image.texture == null) image.color = Background;
        var label = Caption(cell, entry.title);

        // "Editar", arriba a la derecha de la miniatura.
        var edit = Box("Editar", cell, FloatingColor);
        Place(edit, new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(0f, 22f));
        Label(edit, UiText.Get("menu.edit_scene"), 12, TextAnchor.MiddleCenter, TextColor);
        FitToText(edit);
        AccentBar(edit);
        AddButton(edit.gameObject, () => OpenEditor(id));

        // "Publicar" (o "Actualizar" si ya se subió), arriba a la izquierda: al Workshop.
        var publish = Box("Publicar", cell, FloatingColor);
        Place(publish, new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(0f, 22f));
        Label(publish, UiText.Get(entry.workshopId != null ? "workshop.publish_update" : "workshop.publish"), 12, TextAnchor.MiddleCenter, TextColor);
        FitToText(publish);
        AccentBar(publish);
        AddButton(publish.gameObject, () => OpenPublish(id));
        return (cell.GetComponent<Image>(), label, id);
    }

    // En la fila de las teclas, a la izquierda: "Al cerrar la ventana: [Minimizar] [Salir]".
    void CloseSetting(RectTransform footer)
    {
        var setting = new GameObject("Al cerrar", typeof(RectTransform)).GetComponent<RectTransform>();
        setting.SetParent(footer, false);
        setting.anchorMin = Vector2.zero;
        setting.anchorMax = Vector2.one;
        setting.offsetMin = setting.offsetMax = Vector2.zero;
        var row = setting.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 6f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        Localized(Label(setting, "", 12, TextAnchor.MiddleLeft, TextColor), () => UiText.Get("close.label"));
        foreach (bool minimize in new[] { true, false })
        {
            var box = Box(minimize ? "Minimizar" : "Salir", setting, Surface);
            AddButton(box.gameObject, () =>
            {
                CloseToBackground.MinimizeOnClose = minimize;
                RefreshCloseSetting();
            });
            var label = Localized(Label(box, "", 12, TextAnchor.MiddleCenter, TextColor),
                () => UiText.Get(minimize ? "close.minimize" : "close.quit"));
            var element = box.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = label.preferredWidth + 24f;
            _fitted.Add((element, label));
            _closeButtons.Add((box.GetComponent<Image>(), label, minimize));
        }
        RefreshCloseSetting();
    }

    void RefreshCloseSetting()
    {
        bool minimize = CloseToBackground.MinimizeOnClose;
        foreach (var (frame, label, option) in _closeButtons) Paint(frame, label, option == minimize);
    }

    // El nombre "Matte Studio" es un SVG (solo los contornos de las letras, sin la fuente). Unity lo
    // convierte al importarlo en un sprite con antialiasing (un sprite vectorial saldría con dientes
    // de sierra en un Canvas sin MSAA). Las letras miden lo que medía el texto a 22 puntos: 22 unidades
    // del menú por cada 1008 unidades de la fuente (alto de mayúscula a descendente). El SVG solo tiene
    // tinta sin descendentes (758 unidades de alto), de ahí 22 × 758 / 1008. Si faltara, se escribe con Inter.
    const float WordmarkInkHeight = 22f * 758f / 1008f;
    static readonly Vector2 WordmarkInkTopLeft = new(0f, -4.75f);

    void Wordmark(RectTransform brand)
    {
        var sprite = Resources.Load<Sprite>("MatteStudioWordmark");
        if (sprite == null)
        {
            var fallback = Label(brand, "Matte Studio", 22, TextAnchor.MiddleLeft, Accent, strong: true);
            fallback.rectTransform.offsetMin = fallback.rectTransform.offsetMax = Vector2.zero;
            return;
        }

        var rect = new GameObject("Matte Studio", typeof(RectTransform)).GetComponent<RectTransform>();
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
        var image = Picture(cell);
        image.texture = Resources.Load<Texture2D>("Thumbnails/" + SceneSwitcher.SceneName(buildIndex));
        if (image.texture == null) image.color = Background;
        var label = Localized(Caption(cell, SceneSwitcher.DisplayName(buildIndex)), () => SceneSwitcher.DisplayName(buildIndex));
        return (cell.GetComponent<Image>(), label);
    }

    // La miniatura de una celda de escena: todo menos la franja del nombre.
    static RawImage Picture(RectTransform cell)
    {
        var picture = new GameObject("Miniatura", typeof(RectTransform)).GetComponent<RectTransform>();
        picture.SetParent(cell, false);
        picture.anchorMin = Vector2.zero;
        picture.anchorMax = Vector2.one;
        picture.offsetMin = new Vector2(3f, CaptionHeight);
        picture.offsetMax = new Vector2(-3f, -3f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        return image;
    }

    // El nombre, abajo de la celda. (Las celdas de "Mis escenas" se rehacen al cambiar de idioma; las de los
    // fondos se registran con Localized.)
    Text Caption(RectTransform cell, string text)
    {
        var caption = new GameObject("Nombre", typeof(RectTransform)).GetComponent<RectTransform>();
        caption.SetParent(cell, false);
        caption.anchorMin = Vector2.zero;
        caption.anchorMax = new Vector2(1f, 0f);
        caption.pivot = new Vector2(0.5f, 0f);
        caption.offsetMin = Vector2.zero;
        caption.offsetMax = new Vector2(0f, CaptionHeight);
        var label = Label(caption, "", 13, TextAnchor.MiddleCenter, TextColor, strong: true);
        label.text = text;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 9;
        label.resizeTextMaxSize = 13;
        return label;
    }

    (Image frame, Text label) CameraButton(string text, UnityEngine.Events.UnityAction onClick)
    {
        var box = Box(text, _cameraRow, Surface);
        AddButton(box.gameObject, onClick);
        var label = Label(box, text, 13, TextAnchor.MiddleCenter, TextColor);
        box.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Max(120f, label.preferredWidth + 32f);
        return (box.GetComponent<Image>(), label);
    }

    void Heading(RectTransform parent, string name, Func<string> text, float y)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Place(rect, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(ContentWidth, 24f));
        var label = Localized(Label(rect, "", 12, TextAnchor.MiddleLeft, Accent, strong: true), () => text().ToUpperInvariant());
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
    }

    // El ancho de los botones "Menú" y "Salir" sigue al texto, que cambia con el idioma.
    static void FitToText(RectTransform box)
    {
        var label = box.GetComponentInChildren<Text>();
        box.sizeDelta = new Vector2(label.preferredWidth + 30f, box.sizeDelta.y);
    }

    // El botón del editor va pegado al borde derecho del contenido; su ancho sigue al texto.
    void FitEditorButton()
    {
        float width = _editorBox.GetComponentInChildren<Text>().preferredWidth + 28f;
        _editorBox.sizeDelta = new Vector2(width, _editorBox.sizeDelta.y);
        _editorBox.anchoredPosition = new Vector2((ContentWidth - width) * 0.5f, _editorBox.anchoredPosition.y);
    }

    // Idiomas arriba a la derecha, en la fila de la marca, cada uno con su nombre en su idioma
    // ("Español", "简体中文"…, la clave "language.name" de cada tabla), así se encuentra el propio aunque no
    // se entienda el que está puesto.
    void LanguageButtons(RectTransform brand)
    {
        var languages = new GameObject("Idiomas", typeof(RectTransform)).GetComponent<RectTransform>();
        languages.SetParent(brand, false);
        languages.anchorMin = Vector2.zero;
        languages.anchorMax = Vector2.one;
        languages.offsetMin = new Vector2(0f, 2f);
        languages.offsetMax = new Vector2(0f, -2f);
        var row = languages.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 6f;
        row.childAlignment = TextAnchor.MiddleRight;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        foreach (var locale in UiText.Languages)
        {
            var box = Box(locale.Identifier.Code, languages, Surface);
            var captured = locale;
            AddButton(box.gameObject, () => UiText.Choose(captured));
            var label = Label(box, UiText.NativeName(locale), 12, TextAnchor.MiddleCenter, TextColor);
            box.gameObject.AddComponent<LayoutElement>().preferredWidth = label.preferredWidth + 24f;
            _languageButtons.Add((box.GetComponent<Image>(), label, locale));
        }
        RefreshLanguages();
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
