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
/// La ventana de Matte Studio (no sale en la videollamada): el estudio, con una barra a la izquierda y cuatro
/// secciones:
///   - Biblioteca (ControlMenu.Library.cs): lo que sale ahora en la llamada, con su imagen en directo, y todos los
///     fondos en una rejilla: los de Matte Studio, "Mis escenas" (<see cref="MyScenes"/>) y los bajados del Workshop
///     (<see cref="CommunityScenes"/>), con filtros. El editor de escenas (<see cref="SceneSwitcher.OpenEditor"/>) no es
///     una sección (ocupa toda la ventana, sin la barra): lo abren "Nueva escena" y "Editar" en "Mis escenas";
///   - Workshop (ControlMenu.Workshop.cs): explorar, "Mis publicaciones" y la cuenta;
///   - Cámara (ControlMenu.Camera.cs): las webcams del ordenador, la persona de prueba y mostrar a la persona;
///   - Ajustes (ControlMenu.Settings.cs): idioma, qué hace la X de la ventana (<see cref="CloseToBackground"/>) y la
///     versión.
///
///   Tab o el botón "Menú"   enseñar / esconder el estudio (escondido se ve el fondo en toda la ventana)
///   Esc                     cerrar el diálogo abierto o esconder el estudio
///
/// En el ejecutable el estudio sale al arrancar; en el editor de escenas, solo con Tab. Las miniaturas de los fondos
/// son Resources/Thumbnails/&lt;escena&gt;.png (Tools › Animated Background › Hacer miniaturas de las escenas). También
/// pinta el aviso con el nombre de la escena al cambiarla (<see cref="Toast"/>). Se crea solo al arrancar, como
/// <see cref="SceneSwitcher"/>.
///
/// Sigue la marca Matte Studio (la misma que la página de itch.io): el nombre arriba de la barra en Stardom, como en el
/// logo (Resources/MatteStudioWordmarkStacked.svg, de Tools/Brand/make_wordmark.py); el resto, en la fuente Inter (Resources/Fonts, licencia OFL),
/// fondos #14161B / #1E2027, texto #E8E6E3 (claro siempre; el secundario, #A4A7AE) y menta aurora #8FF0C8 solo para
/// títulos y acentos: la marca, lo elegido, el resalte al pasar el ratón y la raya de los avisos. Los iconos son de
/// Lucide (Resources/Icons). Los textos salen traducidos de la tabla "UI" (<see cref="UiText"/>). Inter no tiene letras
/// chinas: las pone Noto Sans SC, su fuente de reserva (Resources/Fonts).
/// </summary>
// _instance lo pone Install y lo quita OnDestroy.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed partial class ControlMenu : MonoBehaviour
{
    // Todo el estudio se mide en esta resolución y se escala a la ventana: más grande, todo sale más pequeño (letra,
    // cajas, barra) y caben más cosas. A 1280×720, la ventana mínima, la letra más pequeña (10) sale a unos 11 px.
    const float ReferenceWidth = 1200f, ReferenceHeight = 675f;
    const float MinWindowWidth = 1280f, MinWindowHeight = 720f;
    const float ToastSeconds = 2.5f;

    // Medidas en unidades de la resolución de referencia.
    const float RailWidth = 72f;            // la barra de las secciones
    const float SidePadding = 24f, TopPadding = 18f, BottomPadding = 14f;
    const float HeaderHeight = 34f;         // el título de cada sección
    const float HeaderActionsTop = 2f, HeaderActionsHeight = 28f; // los botones a la derecha del título
    const float CardWidth = 184f;           // las tarjetas de fondos (Biblioteca y Workshop)
    const float CardPictureHeight = CardWidth * 9f / 16f;
    const float CardHeight = CardPictureHeight + 64f;

    // Colores de la marca.
    static readonly Color Background = new Color32(0x14, 0x16, 0x1B, 0xFF);
    static readonly Color Surface = new Color32(0x1E, 0x20, 0x27, 0xFF);
    static readonly Color Raised = new Color32(0x1A, 0x1C, 0x22, 0xFF);    // recuadros dentro de una sección
    static readonly Color RailColor = new Color32(0x10, 0x12, 0x16, 0xFF);
    static readonly Color Line = new Color32(0x26, 0x29, 0x32, 0xFF);      // bordes
    static readonly Color ButtonColor = new Color32(0x2A, 0x2D, 0x35, 0xFF); // botones dentro de un recuadro
    static readonly Color Accent = new Color32(0x8F, 0xF0, 0xC8, 0xFF);    // menta aurora
    static readonly Color TextColor = new Color32(0xE8, 0xE6, 0xE3, 0xFF);
    static readonly Color Muted = new Color32(0xA4, 0xA7, 0xAE, 0xFF);     // texto secundario
    static readonly Color FloatingColor = new(Background.r, Background.g, Background.b, 0.85f); // botón y aviso

    static ControlMenu _instance;

    // Las secciones del estudio. El editor no es una sección: el botón lo abre.
    enum Section { Library, Workshop, Camera, Settings }

    Font _font, _fontStrong;
    GameObject _panel;
    GameObject _openButton;
    RectTransform _openBox;
    RectTransform _toastBox;
    Text _toastText;
    CanvasGroup _toastGroup;
    float _toastUntil;
    Section _section;
    readonly Dictionary<Section, GameObject> _sections = new();
    readonly List<(Image frame, Text label, RawImage icon, Section section)> _navItems = new();
    // Botones cuyo ancho sigue a su texto, que cambia con el idioma.
    readonly List<(LayoutElement box, Text label)> _fitted = new();
    // Textos que se vuelven a escribir al cambiar de idioma.
    readonly List<(Text label, Func<string> text)> _texts = new();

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

    /// <summary>Aviso de unos segundos abajo en la ventana (no se ve con el estudio abierto). Admite rich text.</summary>
    public static void Toast(string text)
    {
        if (_instance == null) return;
        _instance._toastText.text = text;
        _instance._toastBox.sizeDelta = new Vector2(
            Mathf.Clamp(_instance._toastText.preferredWidth + 48f, 280f, ReferenceWidth - 40f), _instance._toastBox.sizeDelta.y);
        _instance._toastUntil = Time.unscaledTime + ToastSeconds;
    }

    /// <summary>El estudio está abierto (tapa la ventana).</summary>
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
        // En el ejecutable la ventana es el estudio desde el principio (salvo que se abra un .matte: va al editor).
        if (!Application.isEditor && !SceneSwitcher.InEditor && !OpenedFiles.Any) SetOpen(true);
        RefreshOpenButton(); // la primera escena ya se cargó: no llega a OnSceneLoaded
        SceneManager.sceneLoaded += OnSceneLoaded;
        MyScenes.Changed += OnMyScenesChanged;
        CommunityScenes.Changed += OnCommunityChanged;
        Workshop.SessionChanged += OnSessionChanged;
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLanguageChanged;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        MyScenes.Changed -= OnMyScenesChanged;
        CommunityScenes.Changed -= OnCommunityChanged;
        Workshop.SessionChanged -= OnSessionChanged;
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLanguageChanged;
        DestroyLibrary();
        DestroyWorkshop();
        if (_instance == this) _instance = null;
    }

    // ---------- idioma ----------

    void OnLanguageChanged(Locale locale)
    {
        // Las partes que se rehacen (las tarjetas, los diálogos) dejan aquí textos ya destruidos: fuera.
        _texts.RemoveAll(entry => entry.label == null);
        _fitted.RemoveAll(entry => entry.box == null || entry.label == null);
        foreach (var (label, text) in _texts) label.text = text();
        FitToText(_openBox);
        foreach (var (box, label) in _fitted) box.preferredWidth = label.preferredWidth + 24f;
        LibraryLanguageChanged();
        CameraLanguageChanged();
        SettingsLanguageChanged();
        WorkshopLanguageChanged();
        _toastUntil = 0f; // un aviso que quedara a medias estaría en el idioma de antes
    }

    // Escribe el texto ahora y otra vez cada vez que cambie el idioma.
    Text Localized(Text label, Func<string> text)
    {
        label.text = text();
        _texts.Add((label, text));
        return label;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshOpenButton();
        RefreshNav();
        if (_panel.activeSelf) RefreshLibrary();
    }

    // El botón de la esquina, solo con el estudio escondido (abierto queda tapado y no se puede pulsar) y fuera del
    // editor de escenas, que lleva su propia barra arriba con "Salir" (el estudio sigue abriéndose con Tab).
    void RefreshOpenButton() => _openButton.SetActive(!_panel.activeSelf && !SceneSwitcher.InEditor);

    void Update()
    {
        if (OpenedFiles.Any && _panel.activeSelf) SetOpen(false); // se abre el editor para importarlo

        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.tabKey.wasPressedThisFrame && !Typing) SetOpen(!_panel.activeSelf);
            else if (keyboard.escapeKey.wasPressedThisFrame && !Typing && !CloseDialogLayer()) SetOpen(false);
        }

        if (_panel.activeSelf)
        {
            if (_section == Section.Library) UpdateLibrary();
            else if (_section == Section.Camera) UpdateCamera();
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
            CloseDialog();
            return;
        }
        RefreshNav();
        ShowSection(_section);
    }

    // ---------- secciones ----------

    void ShowSection(Section section)
    {
        CloseDialog();
        _section = section;
        foreach (var (key, root) in _sections) root.SetActive(key == section);
        RefreshNav();
        switch (section)
        {
            case Section.Library: OpenLibrary(); break;
            case Section.Workshop: OpenWorkshop(); break;
            case Section.Camera: OpenCamera(); break;
            case Section.Settings: OpenSettings(); break;
        }
    }

    void RefreshNav()
    {
        foreach (var (frame, label, icon, section) in _navItems)
        {
            bool on = section == _section;
            frame.color = on ? Surface : new Color(0f, 0f, 0f, 0f);
            label.color = icon.color = on ? Accent : Muted;
        }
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

    void PickScene(int buildIndex) => SceneSwitcher.Select(buildIndex);

    void PickUserScene(string id) => SceneSwitcher.PlayUserScene(id);

    // Lo elegido va en menta con el texto oscuro (el claro no se lee sobre menta).
    static void Paint(Image frame, Text label, bool selected, Color? normal = null)
    {
        frame.color = selected ? Accent : normal ?? Surface;
        label.color = selected ? Background : TextColor;
    }

    // ---------- construcción ----------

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

        // Botón para abrir el estudio, arriba a la derecha, con una raya menta a la izquierda. Va a la misma altura y con
        // el mismo borde derecho que los botones de la cabecera de una sección ("Nueva escena" en la Biblioteca): abrir
        // y cerrar el estudio no mueve lo que hay bajo el ratón.
        var open = Box("Abrir el estudio", transform, FloatingColor);
        _openBox = open;
        Localized(Label(open, "", 13, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("menu.open") + "  " + KeyHint("Tab"));
        Place(open, new Vector2(1f, 1f), new Vector2(-SidePadding, -TopPadding - HeaderActionsTop), new Vector2(0f, HeaderActionsHeight));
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

        // El estudio: la barra a la izquierda y la sección elegida a la derecha.
        var panel = Box("Estudio", transform, Background);
        Stretch(panel);
        _panel = panel.gameObject;
        Rail(panel);

        var content = new GameObject("Secciones", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(panel, false);
        Stretch(content);
        content.offsetMin = new Vector2(RailWidth, 0f);
        foreach (Section section in Enum.GetValues(typeof(Section)))
        {
            var root = new GameObject(section.ToString(), typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(content, false);
            Stretch(root);
            root.offsetMin = new Vector2(SidePadding, BottomPadding);
            root.offsetMax = new Vector2(-SidePadding, -TopPadding);
            _sections[section] = root.gameObject;
            switch (section)
            {
                case Section.Library: BuildLibrary(root); break;
                case Section.Workshop: BuildWorkshop(root); break;
                case Section.Camera: BuildCamera(root); break;
                case Section.Settings: BuildSettings(root); break;
            }
            root.gameObject.SetActive(false);
        }

        _panel.SetActive(false);
    }

    // La barra de la izquierda: la marca, las secciones y "Salir" abajo del todo.
    void Rail(RectTransform panel)
    {
        var rail = Box("Barra", panel, RailColor);
        rail.anchorMin = Vector2.zero;
        rail.anchorMax = new Vector2(0f, 1f);
        rail.pivot = new Vector2(0f, 0.5f);
        rail.offsetMin = Vector2.zero;
        rail.offsetMax = new Vector2(RailWidth, 0f);
        var layout = rail.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(7, 7, 14, 10);
        layout.spacing = 4f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var brand = new GameObject("Marca", typeof(RectTransform)).GetComponent<RectTransform>();
        brand.SetParent(rail, false);
        brand.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
        Wordmark(brand);

        NavItem(rail, "Icons/Library", () => UiText.Get("nav.library"), () => ShowSection(Section.Library), Section.Library);
        NavItem(rail, "Icons/Globe", () => UiText.Get("nav.workshop"), () => ShowSection(Section.Workshop), Section.Workshop);
        NavItem(rail, "Icons/Video", () => UiText.Get("nav.camera"), () => ShowSection(Section.Camera), Section.Camera);
        NavItem(rail, "Icons/Settings", () => UiText.Get("nav.settings"), () => ShowSection(Section.Settings), Section.Settings);

        var spacer = new GameObject("Hueco", typeof(RectTransform));
        spacer.transform.SetParent(rail, false);
        spacer.AddComponent<LayoutElement>().flexibleHeight = 1f;

        // "Salir" cierra Matte Studio de verdad, aunque la X solo esconda la ventana.
        NavItem(rail, "Icons/Exit", () => UiText.Get("app.quit"), CloseToBackground.Quit, null);
    }

    // "Matte / Studio" en Stardom, en dos líneas y centrado arriba de la barra. Es un SVG (Stardom no se puede poner en
    // el repositorio: solo sus contornos), que Unity convierte en textura con antialiasing (el Canvas no tiene MSAA).
    // Si faltara, se escribe con Inter.
    const float WordmarkWidth = 50f;

    void Wordmark(RectTransform brand)
    {
        var sprite = Resources.Load<Sprite>("MatteStudioWordmarkStacked");
        if (sprite == null)
        {
            var name = Label(brand, "Matte\nStudio", 12, TextAnchor.UpperCenter, Accent, strong: true);
            name.lineSpacing = 0.9f;
            return;
        }

        var rect = new GameObject("Matte Studio", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(brand, false);
        float aspect = sprite.rect.width / sprite.rect.height;
        Place(rect, new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(WordmarkWidth, WordmarkWidth / aspect));
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    // Un botón de la barra: el icono y su nombre debajo. Con sección, se pinta en menta mientras se ve esa sección.
    void NavItem(RectTransform rail, string icon, Func<string> text, UnityEngine.Events.UnityAction onClick, Section? section)
    {
        var item = Box(icon, rail, new Color(0f, 0f, 0f, 0f));
        item.gameObject.AddComponent<LayoutElement>().preferredHeight = 50f;
        AddButton(item.gameObject, onClick);

        var picture = new GameObject("Icono", typeof(RectTransform)).GetComponent<RectTransform>();
        picture.SetParent(item, false);
        Place(picture, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(20f, 20f));
        var image = picture.gameObject.AddComponent<RawImage>();
        image.texture = Resources.Load<Texture2D>(icon);
        image.color = Muted;
        image.raycastTarget = false;

        var label = Localized(Label(item, "", 10, TextAnchor.LowerCenter, Muted), text);
        label.rectTransform.offsetMin = new Vector2(0f, 6f);
        label.rectTransform.offsetMax = Vector2.zero;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (section is Section s) _navItems.Add((item.GetComponent<Image>(), label, image, s));
    }

    // El título arriba de una sección. Devuelve la fila de la derecha, para sus botones.
    RectTransform SectionHeader(RectTransform root, Func<string> title)
    {
        var header = Strip(root, "Cabecera", 0f, HeaderHeight);
        var titleBox = Strip(header, "Título", 0f, 30f);
        var titleLabel = Localized(Label(titleBox, "", 22, TextAnchor.MiddleLeft, TextColor, strong: true), title);
        titleLabel.rectTransform.offsetMin = titleLabel.rectTransform.offsetMax = Vector2.zero;

        var actions = new GameObject("Acciones", typeof(RectTransform)).GetComponent<RectTransform>();
        actions.SetParent(header, false);
        Place(actions, new Vector2(1f, 1f), new Vector2(0f, -HeaderActionsTop), new Vector2(520f, HeaderActionsHeight));
        var row = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8f;
        row.childAlignment = TextAnchor.MiddleRight;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;
        return actions;
    }

    // ---------- piezas de la interfaz ----------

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

    // Ocupa todo su padre.
    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    // Una franja de todo el ancho del padre, a esa distancia de arriba y con ese alto.
    static RectTransform Strip(RectTransform parent, string name, float top, float height)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(0f, -top - height);
        rect.offsetMax = new Vector2(0f, -top);
        return rect;
    }

    // Lo que queda del padre entre esa distancia de arriba y esa de abajo.
    static RectTransform Fill(RectTransform parent, string name, float top, float bottom)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Stretch(rect);
        rect.offsetMin = new Vector2(0f, bottom);
        rect.offsetMax = new Vector2(0f, -top);
        return rect;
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

    // Una fila que reparte sus hijos de izquierda a derecha (o desde la derecha), ocupando su padre.
    static RectTransform Row(RectTransform parent, string name, TextAnchor alignment, float spacing = 6f)
    {
        var row = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(parent, false);
        Stretch(row);
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childAlignment = alignment;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        return row;
    }

    // Un botón con texto en una fila; su ancho sigue al texto. Con accent, en menta (el principal).
    (Image frame, Text label) RowButton(RectTransform row, string text, UnityEngine.Events.UnityAction onClick, bool accent = false,
        Color? color = null)
    {
        var box = Box(text, row, color ?? Surface);
        AddButton(box.gameObject, onClick ?? (() => { }));
        var label = Label(box, text, 12, TextAnchor.MiddleCenter, TextColor);
        box.gameObject.AddComponent<LayoutElement>().preferredWidth = label.preferredWidth + 24f;
        var frame = box.GetComponent<Image>();
        if (accent) Paint(frame, label, true);
        return (frame, label);
    }

    // Como RowButton, pero el texto se traduce otra vez al cambiar de idioma (y el ancho le sigue).
    (Image frame, Text label) LocalizedButton(RectTransform row, Func<string> text, UnityEngine.Events.UnityAction onClick,
        bool accent = false, Color? color = null)
    {
        var (frame, label) = RowButton(row, text(), onClick, accent, color);
        Localized(label, text);
        _fitted.Add((frame.GetComponent<LayoutElement>(), label));
        return (frame, label);
    }

    // El ancho de un botón suelto sigue al texto, que cambia con el idioma.
    static void FitToText(RectTransform box)
    {
        var label = box.GetComponentInChildren<Text>();
        box.sizeDelta = new Vector2(label.preferredWidth + 30f, box.sizeDelta.y);
    }

    // Un encabezado pequeño en menta, en mayúsculas ("WEBCAM", "AHORA EN LA LLAMADA").
    Text Eyebrow(RectTransform parent, Func<string> text)
    {
        var label = Localized(Label(parent, "", 11, TextAnchor.MiddleLeft, Accent, strong: true), () => text().ToUpperInvariant());
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        return label;
    }

    // Una rejilla de tarjetas que se desplaza con la rueda; caben tantas columnas como deje el ancho. Devuelve la vista
    // y el contenido, donde van las tarjetas.
    static (GameObject view, RectTransform content) ScrollGrid(RectTransform area, string name)
    {
        var (view, content) = ScrollArea(area, name);
        var layout = content.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(CardWidth, CardHeight);
        layout.spacing = new Vector2(14f, 14f);
        layout.constraint = GridLayoutGroup.Constraint.Flexible;
        layout.childAlignment = TextAnchor.UpperLeft;
        return (view, content);
    }

    // Una lista de filas que se desplaza con la rueda.
    static (GameObject view, RectTransform content) ScrollList(RectTransform area, string name, float spacing = 6f)
    {
        var (view, content) = ScrollArea(area, name);
        var list = content.gameObject.AddComponent<VerticalLayoutGroup>();
        list.spacing = spacing;
        list.childControlWidth = list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        return (view, content);
    }

    static (GameObject view, RectTransform content) ScrollArea(RectTransform area, string name)
    {
        var view = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        view.SetParent(area, false);
        Stretch(view);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // para recibir la rueda

        var content = new GameObject("Contenido", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        return (view.gameObject, content);
    }

    // Una tarjeta de fondo (Biblioteca y Workshop): la miniatura, que lo pone con un clic, el título con su origen a la
    // derecha y una fila de botones abajo. La que sale en la llamada lleva el borde en menta y una etiqueta.
    (RawImage picture, RectTransform actions) Card(RectTransform parent, string title, string source, bool live,
        UnityEngine.Events.UnityAction use)
    {
        var card = Box(title, parent, live ? Accent : Line);
        var inner = Box("Fondo", card, Surface);
        Stretch(inner);
        float border = live ? 2f : 1f;
        inner.offsetMin = new Vector2(border, border);
        inner.offsetMax = new Vector2(-border, -border);

        var pictureBox = Strip(inner, "Miniatura", 0f, CardPictureHeight - border);
        var picture = pictureBox.gameObject.AddComponent<RawImage>();
        picture.color = Background;
        if (use != null) AddButton(pictureBox.gameObject, use);
        if (live)
        {
            var tag = Box("En la llamada", pictureBox, Accent);
            Place(tag, new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(0f, 18f));
            Label(tag, UiText.Get("library.live"), 10, TextAnchor.MiddleCenter, Background, strong: true); // la tarjeta se rehace al cambiar de idioma
            FitToText(tag);
            tag.GetComponent<Image>().raycastTarget = false;
        }

        var titleRow = Strip(inner, "Título", CardPictureHeight + 6f, 18f);
        var name = Label(titleRow, title, 13, TextAnchor.MiddleLeft, TextColor, strong: true);
        name.supportRichText = false; // títulos de otras personas
        name.rectTransform.offsetMin = new Vector2(10f, 0f);
        name.rectTransform.offsetMax = new Vector2(-10f, 0f);
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.verticalOverflow = VerticalWrapMode.Truncate;
        name.resizeTextForBestFit = true;
        name.resizeTextMinSize = 9;
        name.resizeTextMaxSize = 13;
        if (!string.IsNullOrEmpty(source))
        {
            var from = Label(titleRow, source, 10, TextAnchor.MiddleRight, Muted);
            from.supportRichText = false; // nombres de otras personas
            from.horizontalOverflow = HorizontalWrapMode.Overflow;
            float width = Mathf.Min(from.preferredWidth + 2f, CardWidth * 0.45f);
            from.rectTransform.anchorMin = new Vector2(1f, 0f);
            from.rectTransform.offsetMin = new Vector2(-10f - width, 0f);
            from.rectTransform.offsetMax = new Vector2(-10f, 0f);
            name.rectTransform.offsetMax = new Vector2(-width - 16f, 0f);
        }

        var actions = new GameObject("Botones", typeof(RectTransform)).GetComponent<RectTransform>();
        actions.SetParent(inner, false);
        actions.anchorMin = Vector2.zero;
        actions.anchorMax = new Vector2(1f, 0f);
        actions.pivot = new Vector2(0.5f, 0f);
        actions.offsetMin = new Vector2(8f, 8f);
        actions.offsetMax = new Vector2(-8f, 30f);
        var row = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 6f;
        row.childAlignment = TextAnchor.MiddleLeft;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = true;
        row.childForceExpandHeight = true;
        return (picture, actions);
    }

    // Un botón de la fila de una tarjeta (reparten el ancho entre todos).
    (Image frame, Text label) CardButton(RectTransform actions, string text, UnityEngine.Events.UnityAction onClick, bool accent = false)
    {
        var (frame, label) = RowButton(actions, text, onClick, accent, ButtonColor);
        var element = frame.GetComponent<LayoutElement>();
        element.preferredWidth = -1f;
        element.minWidth = label.preferredWidth + 12f;
        label.rectTransform.offsetMin = new Vector2(2f, 0f);
        label.rectTransform.offsetMax = new Vector2(-2f, 0f);
        label.fontSize = 11;
        return (frame, label);
    }

    // La imagen que sale por la cámara virtual, para verla en el estudio (16:9, encajada en su recuadro).
    static RawImage LivePicture(RectTransform parent)
    {
        var rect = new GameObject("En directo", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Stretch(rect);
        var image = rect.gameObject.AddComponent<RawImage>();
        image.color = Color.white;
        image.raycastTarget = false;
        var fitter = rect.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = 16f / 9f;
        return image;
    }

    InputField Field(RectTransform box, Func<string> hint, int limit, bool multiLine)
    {
        var frame = box.gameObject.AddComponent<Image>();
        frame.color = Surface;
        var text = Label(box, "", 13, multiLine ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, TextColor);
        text.supportRichText = false;
        text.horizontalOverflow = multiLine ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.rectTransform.offsetMin = new Vector2(8f, 4f);
        text.rectTransform.offsetMax = new Vector2(-8f, -4f);
        var placeholder = Localized(Label(box, "", 13, multiLine ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft,
            new Color(TextColor.r, TextColor.g, TextColor.b, 0.4f)), hint);
        placeholder.rectTransform.offsetMin = new Vector2(8f, 4f);
        placeholder.rectTransform.offsetMax = new Vector2(-8f, -4f);

        var field = box.gameObject.AddComponent<InputField>();
        field.targetGraphic = frame;
        field.textComponent = text;
        field.placeholder = placeholder;
        field.characterLimit = limit;
        field.lineType = multiLine ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
        field.customCaretColor = true;
        field.caretColor = Accent;
        field.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.35f);
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        return field;
    }

    // Un campo de búsqueda con la lupa delante.
    InputField SearchField(RectTransform parent, Func<string> hint, int limit)
    {
        var field = Field(parent, hint, limit, multiLine: false);
        var icon = new GameObject("Lupa", typeof(RectTransform)).GetComponent<RectTransform>();
        icon.SetParent(parent, false);
        Place(icon, new Vector2(0f, 0.5f), new Vector2(9f, 0f), new Vector2(14f, 14f));
        var image = icon.gameObject.AddComponent<RawImage>();
        image.texture = Resources.Load<Texture2D>("Icons/Search");
        image.color = Muted;
        image.raycastTarget = false;
        foreach (var graphic in new Graphic[] { field.textComponent, field.placeholder })
            graphic.rectTransform.offsetMin = new Vector2(30f, 4f);
        return field;
    }

    // Una miniatura del disco, guardada mientras el archivo no cambie.
    static Texture2D DiskThumbnail(Dictionary<string, (DateTime stamp, Texture2D texture)> cache, string id, string path)
    {
        if (!System.IO.File.Exists(path)) return null;
        var stamp = System.IO.File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(id, out var cached))
        {
            if (cached.stamp == stamp) return cached.texture;
            Destroy(cached.texture);
            cache.Remove(id);
        }
        try
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Miniatura: " + id };
            if (!texture.LoadImage(System.IO.File.ReadAllBytes(path), true))
            {
                Destroy(texture);
                return null;
            }
            cache[id] = (stamp, texture);
            return texture;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Quita del caché las miniaturas de las que ya no están.
    static void ForgetThumbnails(Dictionary<string, (DateTime stamp, Texture2D texture)> cache, HashSet<string> keep)
    {
        foreach (var id in new List<string>(cache.Keys))
        {
            if (keep.Contains(id)) continue;
            Destroy(cache[id].texture);
            cache.Remove(id);
        }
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
