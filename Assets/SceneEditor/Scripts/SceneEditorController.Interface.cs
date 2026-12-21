using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// El panel del editor de escenas, el recuadro de la pieza elegida y el paso de puntos de la escena al lienzo.
// Todo en un lienzo propio de la ventana: nada de esto sale por la cámara virtual.
public sealed partial class SceneEditorController
{
    // Colores de la marca (los mismos que ControlMenu).
    static readonly Color Background = new Color32(0x14, 0x16, 0x1B, 0xFF);
    static readonly Color Surface = new Color32(0x1E, 0x20, 0x27, 0xFF);
    static readonly Color Accent = new Color32(0x8F, 0xF0, 0xC8, 0xFF);
    static readonly Color TextColor = new Color32(0xE8, 0xE6, 0xE3, 0xFF);
    static readonly Color PanelColor = new(Background.r, Background.g, Background.b, 0.88f);
    static readonly Color FullColor = new Color32(0xF0, 0x8F, 0x8F, 0xFF);

    // Medidas en la resolución de referencia (960×540), como el menú.
    const float PanelWidth = 212f, Pad = 10f, RowHeight = 24f, Gap = 4f;
    const int PieceColumns = 2;
    // Tarjetas de pieza: miniatura (4:3, como PieceThumbnails) y el nombre debajo. Se deja sitio a la derecha
    // para la barra de desplazamiento.
    const float ScrollbarWidth = 4f, ScrollbarGap = 4f, PieceNameHeight = 16f;
    static float PieceCardWidth => (PanelWidth - 2f * Pad - ScrollbarWidth - ScrollbarGap - (PieceColumns - 1) * Gap) / PieceColumns;
    static float PieceCardHeight => 3f + (PieceCardWidth - 6f) * 0.75f + PieceNameHeight + 2f;
    static readonly Color MutedText = new(TextColor.r, TextColor.g, TextColor.b, 0.6f);

    Font _font, _fontStrong;
    RectTransform _canvas, _selection, _pieceGrid, _help, _catalogPanel, _tip, _sceneMenu, _sceneBlocker, _moreButton, _helpButton;
    RawImage _catalogIcon;
    Text _tipText;
    int _capacityPercent;
    Image _capacityFill;
    Text _capacityText, _fovText, _deleteLabel;
    Slider _fovSlider;
    InputField _nameField;
    PieceThumbnails _thumbnails;
    // Pestañas de categoría: el texto y la raya de debajo, menta en la elegida.
    readonly List<(Text label, Image underline, string category)> _categoryTabs = new();
    string _category;
    readonly List<(Text label, Func<string> text)> _texts = new();
    // Botones que se pintan en menta mientras su opción está activa.
    // label: texto o icono; off: el fondo cuando no está activa.
    readonly List<(Image frame, Graphic label, Func<bool> on, Color off)> _toggles = new();
    // Textos de botón que se encogen para caber en su ancho (se vuelven a medir al cambiar de idioma).
    readonly List<(Text label, float width, int size)> _shrunk = new();

    // ---------- de la escena al lienzo ----------

    // Un punto del mundo en el lienzo del editor; null si queda detrás de la cámara.
    Vector2? ToCanvas(Vector3 world)
    {
        var viewport = viewCamera.WorldToViewportPoint(world);
        if (viewport.z <= 0f) return null;
        var corners = _previewCorners;
        preview.GetWorldCorners(corners);
        // Del punto en la cámara (0..1) a la imagen de la ventana y de ahí al lienzo.
        var screen = Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], viewport.x),
            Vector3.Lerp(corners[1], corners[2], viewport.x), viewport.y);
        return ScreenToCanvas(screen);
    }

    readonly Vector3[] _previewCorners = new Vector3[4];

    Vector2? ScreenToCanvas(Vector2 screen) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, null, out var local) ? local : null;

    // Recuadro menta alrededor de la pieza elegida.
    void UpdateSelectionFrame()
    {
        Vector2 min = default, max = default;
        bool show = _selected >= 0 && !ControlMenu.IsOpen && ScreenRect(_pieces[_selected], out min, out max);
        _selection.gameObject.SetActive(show);
        if (!show) return;
        _selection.anchoredPosition = min;
        _selection.sizeDelta = max - min;
    }

    // Lo que ocupa la pieza en el lienzo (las esquinas de la caja de sus mallas, proyectadas).
    bool ScreenRect(Transform piece, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);
        bool any = false;
        foreach (var renderer in piece.GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
            var b = renderer.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                if (ToCanvas(corner) is not Vector2 local) continue;
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
                any = true;
            }
        }
        return any;
    }

    // ---------- refrescar ----------

    void RefreshCapacity()
    {
        if (_capacityFill == null) return;
        float used = Mathf.Clamp01((float)_doc.SizeBytes / SceneDoc.MaxBytes);
        _capacityFill.rectTransform.anchorMax = new Vector2(used, 1f);
        _capacityFill.color = used >= 0.95f ? FullColor : Accent;
        _capacityPercent = Mathf.CeilToInt(used * 100f);
        _capacityText.text = $"{_capacityPercent} %";
    }

    void RefreshFov()
    {
        if (_fovSlider == null) return;
        _fovSlider.SetValueWithoutNotify(_doc.camera.fov);
        _fovText.text = UiText.Get("editor.fov", Mathf.RoundToInt(_doc.camera.fov));
    }

    void RefreshToggles()
    {
        foreach (var (frame, label, on, off) in _toggles)
        {
            bool active = on();
            frame.color = active ? Accent : off;
            label.color = active ? Background : TextColor;
        }
        RefreshHandleToggles();
        string delete = UiText.Get(DeleteArmed ? "editor.confirm" : "editor.delete");
        if (_deleteLabel != null && _deleteLabel.text != delete) _deleteLabel.text = delete; // null hasta abrir el menú
    }

    void RefreshName()
    {
        if (_nameField != null && !_nameField.isFocused) _nameField.SetTextWithoutNotify(Title);
    }

    void ShowCategory(string category)
    {
        _category = category;
        foreach (var (label, underline, tab) in _categoryTabs)
        {
            bool on = tab == category;
            label.color = on ? Accent : MutedText;
            underline.enabled = on;
        }
        foreach (Transform child in _pieceGrid) Destroy(child.gameObject);
        _pieceGrid.anchoredPosition = Vector2.zero; // la lista, desde arriba
        if (catalog == null) return;
        foreach (var piece in catalog.pieces)
            if (PieceCatalog.Category(piece) == category) PieceCard(piece);
    }

    // Una pieza del catálogo: su miniatura y su nombre. Clic para añadirla delante de la cámara.
    void PieceCard(PieceCatalog.Piece piece)
    {
        var card = NewRect(piece.id, _pieceGrid);
        card.gameObject.AddComponent<Image>().color = Surface;

        var picture = NewRect("Miniatura", card);
        picture.anchorMin = Vector2.zero;
        picture.anchorMax = Vector2.one;
        picture.offsetMin = new Vector2(3f, PieceNameHeight + 2f);
        picture.offsetMax = new Vector2(-3f, -3f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.raycastTarget = false;
        image.texture = _thumbnails != null ? _thumbnails.Get(piece.id) : null;
        if (image.texture == null) image.color = Background;

        var caption = NewRect("Nombre", card);
        caption.anchorMin = Vector2.zero;
        caption.anchorMax = new Vector2(1f, 0f);
        caption.pivot = new Vector2(0.5f, 0f);
        caption.offsetMin = new Vector2(0f, 1f);
        caption.offsetMax = new Vector2(0f, PieceNameHeight + 1f);
        var label = Label(caption, PieceCatalog.DisplayName(piece), 10, TextAnchor.MiddleCenter, TextColor);
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        ShrinkToFit(label, PieceCardWidth - 8f, 10);

        Hover(card, () => Add(piece));
    }

    // Capa menta casi transparente al pasar el ratón y al pulsar, y el clic (como los botones del panel).
    static void Hover(RectTransform box, Action onClick)
    {
        var hover = NewRect("Resalte", box);
        hover.anchorMin = Vector2.zero;
        hover.anchorMax = Vector2.one;
        hover.offsetMin = hover.offsetMax = Vector2.zero;
        var overlay = hover.gameObject.AddComponent<Image>();
        overlay.color = Accent;
        overlay.raycastTarget = false;
        var button = box.gameObject.AddComponent<UnityEngine.UI.Button>();
        button.targetGraphic = overlay;
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.26f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => onClick());
    }

    // ---------- construir ----------

    void BuildInterface()
    {
        _font = Resources.Load<Font>("Fonts/Inter-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _fontStrong = Resources.Load<Font>("Fonts/Inter-SemiBold") ?? _font;

        var canvasGo = new GameObject("Scene Editor UI");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50; // debajo del menú (100)
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(960f, 540f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        _canvas = (RectTransform)canvasGo.transform;

        // Recuadro de la pieza elegida: cuatro rayas, sin bloquear el ratón.
        _selection = NewRect("Selección", _canvas);
        _selection.anchorMin = _selection.anchorMax = new Vector2(0.5f, 0.5f);
        _selection.pivot = Vector2.zero;
        for (int side = 0; side < 4; side++)
        {
            var line = NewRect("Borde", _selection);
            bool vertical = side < 2;
            line.anchorMin = vertical ? new Vector2(side, 0f) : new Vector2(0f, side - 2);
            line.anchorMax = vertical ? new Vector2(side, 1f) : new Vector2(1f, side - 2);
            line.sizeDelta = vertical ? new Vector2(1.5f, 0f) : new Vector2(0f, 1.5f);
            var image = line.gameObject.AddComponent<Image>();
            image.color = new Color(Accent.r, Accent.g, Accent.b, 0.6f);
            image.raycastTarget = false;
        }
        _selection.gameObject.SetActive(false);

        // Arriba, una barra fina con todo lo que no es el catálogo: la escena a la izquierda, mover / girar / escalar
        // en el centro y la cámara a la derecha, con "Salir" en la esquina (el botón del menú no sale en el editor).
        BuildTip();
        TopBar();

        // A la izquierda, solo el catálogo: pestañas por categoría (solo texto, con una raya bajo la elegida) y la
        // lista de piezas de la elegida, con miniatura. Se pliega (botón de la barra o C) para ver la escena entera.
        _catalogPanel = NewRect("Catálogo", _canvas);
        var panel = _catalogPanel;
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 0.5f);
        panel.offsetMin = Vector2.zero;
        panel.offsetMax = new Vector2(PanelWidth, -TopBarHeight);
        panel.gameObject.AddComponent<Image>().color = PanelColor;
        panel.SetAsFirstSibling(); // debajo de la barra, de su aviso y del menú de la escena

        float y = -Pad;
        if (catalog != null && catalog.categories.Length > 0)
        {
            var tabs = Grid(panel, ref y, catalog.categories.Length, 4, 20f);
            var line = Row(panel, ref y, 1f);
            line.offsetMin += new Vector2(0f, Gap); // pegada a las pestañas
            line.offsetMax += new Vector2(0f, Gap);
            line.gameObject.AddComponent<Image>().color = Surface;
            foreach (var category in catalog.categories) CategoryTab(tabs, category);
        }
        PieceList(panel, y - 2f, Pad);
        _thumbnails = catalog != null ? PieceThumbnails.Create(transform, catalog) : null;
        if (catalog != null && catalog.categories.Length > 0) ShowCategory(catalog.categories[0]);

        BuildInspector();

        // Ayuda: las teclas, colgando del botón "?" de la barra (borde derecho con borde derecho; ver ToggleHelp).
        _help = NewRect("Teclas", _canvas);
        _help.anchorMin = _help.anchorMax = new Vector2(0.5f, 0.5f);
        _help.pivot = Vector2.one;
        _help.sizeDelta = new Vector2(330f, 262f);
        _help.gameObject.AddComponent<Image>().color = PanelColor;
        var helpText = Localized(Label(_help, "", 11, TextAnchor.UpperLeft, TextColor), () => UiText.Get("editor.shortcuts"));
        helpText.rectTransform.offsetMin = new Vector2(Pad, Pad);
        helpText.rectTransform.offsetMax = new Vector2(-Pad, -Pad);
        helpText.lineSpacing = 1.15f;
        _help.gameObject.SetActive(false);
        _tip.SetAsLastSibling();
    }

    // ---------- la barra de arriba ----------

    const float TopBarHeight = 34f, IconSize = 28f;
    static readonly Color Clear = new(0f, 0f, 0f, 0f);

    void TopBar()
    {
        var bar = NewRect("Barra", _canvas);
        bar.anchorMin = new Vector2(0f, 1f);
        bar.anchorMax = Vector2.one;
        bar.pivot = new Vector2(0.5f, 1f);
        bar.offsetMin = new Vector2(0f, -TopBarHeight);
        bar.offsetMax = Vector2.zero;
        bar.gameObject.AddComponent<Image>().color = PanelColor;

        // La escena: plegar el catálogo, el nombre (se cambia escribiendo), la capacidad, deshacer, rehacer, guardar
        // y "…" con el resto (nueva, copia, borrar y archivos .matte).
        var scene = Group(bar, 0f, 6f);
        _catalogIcon = IconButton(scene, "Icons/PanelClose", () => $"{UiText.Get("editor.catalog")}  <b>C</b>", ToggleCatalog).icon;
        Separator(scene);
        var name = Slot(scene, 150f, 24f);
        _nameField = NameField(name);
        ((RectTransform)_nameField.transform).offsetMax = Vector2.zero;
        var capacity = Slot(scene, 40f, 24f);
        _capacityText = Label(capacity, "", 11, TextAnchor.UpperCenter, TextColor);
        var track = NewRect("Capacidad", capacity);
        track.anchorMin = new Vector2(0f, 0f);
        track.anchorMax = new Vector2(1f, 0f);
        track.pivot = new Vector2(0.5f, 0f);
        track.offsetMin = new Vector2(4f, 3f);
        track.offsetMax = new Vector2(-4f, 6f);
        track.gameObject.AddComponent<Image>().color = Surface;
        var fill = NewRect("Lleno", track);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        _capacityFill = fill.gameObject.AddComponent<Image>();
        _capacityFill.raycastTarget = false;
        capacity.gameObject.AddComponent<Image>().color = Clear; // para el aviso
        Tip(capacity, () => UiText.Get("editor.capacity", _capacityPercent));
        Separator(scene);
        IconButton(scene, "Icons/Undo", () => $"{UiText.Get("editor.undo")}  <b>Ctrl+Z</b>", Undo);
        IconButton(scene, "Icons/Redo", () => $"{UiText.Get("editor.redo")}  <b>Ctrl+Y</b>", Redo);
        IconButton(scene, "Icons/Save", () => $"{UiText.Get("editor.save")}  <b>Ctrl+S</b>", Save);
        var more = IconButton(scene, "Icons/More", () => UiText.Get("editor.scene"), OpenSceneMenu,
            () => _sceneMenu != null && _sceneMenu.gameObject.activeSelf);
        _moreButton = more.frame.rectTransform;

        // Las herramientas de Unity en el centro: mano / mover / girar / escalar (Q W E R), la elegida en menta, y sus
        // dos interruptores: centro o pivote (Z), local o global (X).
        var tools = Group(bar, 0.5f, 0f);
        Tool(tools, "Icons/Hand", "editor.view_tool", "Q", SceneEditorGizmo.Mode.View);
        Tool(tools, "Icons/Move3d", "editor.move", "W", SceneEditorGizmo.Mode.Move);
        Tool(tools, "Icons/Rotate3d", "editor.rotate", "E", SceneEditorGizmo.Mode.Rotate);
        Tool(tools, "Icons/Scale3d", "editor.scale", "R", SceneEditorGizmo.Mode.Scale);
        Separator(tools);
        _pivotIcon = IconButton(tools, PivotIcon, () => $"{UiText.Get(PivotName)}  <b>Z</b>", TogglePivot).icon;
        _spaceIcon = IconButton(tools, SpaceIcon, () => $"{UiText.Get(SpaceName)}  <b>X</b>", ToggleSpace).icon;

        // La cámara: campo de visión, volver al encuadre de siempre y animar; la ayuda, y salir.
        var view = Group(bar, 1f, -6f);
        var fov = Slot(view, 150f, 24f);
        var fovLabel = NewRect("Campo de visión", fov);
        fovLabel.anchorMin = Vector2.zero;
        fovLabel.anchorMax = new Vector2(0.42f, 1f);
        fovLabel.offsetMin = fovLabel.offsetMax = Vector2.zero;
        _fovText = Label(fovLabel, "", 11, TextAnchor.MiddleLeft, TextColor);
        _fovSlider = Slider(fov, SceneCamera.MinFov, SceneCamera.MaxFov, SetFov, split: 0.44f);
        IconButton(view, "Icons/ResetView", () => UiText.Get("editor.reset_view"), ResetCamera);
        IconButton(view, "Icons/Animate", () => UiText.Get("editor.animate"),
            () => PieceAnimator.Paused = !PieceAnimator.Paused, () => !PieceAnimator.Paused);
        Separator(view);
        _helpButton = IconButton(view, "Icons/Help", () => UiText.Get("editor.keys"), ToggleHelp,
            () => _help != null && _help.gameObject.activeSelf).frame.rectTransform;
        Separator(view);
        IconButton(view, "Icons/Exit", () => UiText.Get("editor.exit"), Exit);
    }

    // Una fila de botones de la barra, a la izquierda (0), en el centro (0.5) o a la derecha (1).
    RectTransform Group(RectTransform bar, float side, float x)
    {
        var group = NewRect("Grupo", bar);
        group.anchorMin = group.anchorMax = group.pivot = new Vector2(side, 0.5f);
        group.anchoredPosition = new Vector2(x, 0f);
        group.sizeDelta = new Vector2(0f, IconSize);
        var layout = group.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 2f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        group.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        return group;
    }

    RectTransform Slot(RectTransform group, float width, float height)
    {
        var slot = NewRect("Hueco", group);
        var size = slot.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = size.minWidth = width;
        size.preferredHeight = size.minHeight = height;
        return slot;
    }

    void Separator(RectTransform group)
    {
        var line = NewRect("Raya", Slot(group, 9f, 18f));
        line.anchorMin = new Vector2(0.5f, 0f);
        line.anchorMax = new Vector2(0.5f, 1f);
        line.sizeDelta = new Vector2(1f, 0f);
        line.gameObject.AddComponent<Image>().color = Surface;
    }

    // Un botón cuadrado con un icono (Lucide, en Shared/Resources/Icons). Su nombre sale debajo al pasar el ratón.
    // Con `on`, se pinta en menta mientras su opción está activa.
    (Image frame, RawImage icon) IconButton(RectTransform group, string icon, Func<string> tip, Action onClick, Func<bool> on = null)
    {
        var (frame, _) = Button(group, () => "", onClick, localized: false);
        frame.color = Clear;
        var size = frame.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = size.preferredHeight = IconSize;
        var picture = NewRect("Icono", frame.rectTransform);
        picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0.5f, 0.5f);
        picture.sizeDelta = new Vector2(18f, 18f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.texture = Resources.Load<Texture2D>(icon);
        image.raycastTarget = false;
        if (on != null) _toggles.Add((frame, image, on, Clear));
        Tip(frame.rectTransform, tip);
        return (frame, image);
    }

    void Tool(RectTransform group, string icon, string name, string key, SceneEditorGizmo.Mode mode) =>
        IconButton(group, icon, () => $"{UiText.Get(name)}  <b>{key}</b>", () => SetMode(mode), () => _gizmo.CurrentMode == mode);

    // Los dos interruptores enseñan lo que está puesto, como en la barra de Unity.
    RawImage _pivotIcon, _spaceIcon;
    bool PivotIsCenter => s_pivot == SceneEditorGizmo.PivotMode.Center;
    bool SpaceIsLocal => s_space == SceneEditorGizmo.PivotRotation.Local;
    string PivotIcon => PivotIsCenter ? "Icons/PivotCenter" : "Icons/PivotPoint";
    string PivotName => PivotIsCenter ? "editor.pivot_center" : "editor.pivot_pivot";
    string SpaceIcon => SpaceIsLocal ? "Icons/Local" : "Icons/Globe";
    string SpaceName => SpaceIsLocal ? "editor.space_local" : "editor.space_global";

    // Lo que enseñan ahora (para cargar el icono solo al cambiar).
    (bool center, bool local)? _handleToggles;

    void RefreshHandleToggles()
    {
        if (_pivotIcon == null || _handleToggles == (PivotIsCenter, SpaceIsLocal)) return;
        _handleToggles = (PivotIsCenter, SpaceIsLocal);
        _pivotIcon.texture = Resources.Load<Texture2D>(PivotIcon);
        _spaceIcon.texture = Resources.Load<Texture2D>(SpaceIcon);
    }

    void ToggleCatalog()
    {
        bool show = !_catalogPanel.gameObject.activeSelf;
        _catalogPanel.gameObject.SetActive(show);
        _catalogIcon.texture = Resources.Load<Texture2D>(show ? "Icons/PanelClose" : "Icons/PanelOpen");
    }

    // Las teclas, debajo del botón "?" y alineadas con su borde derecho, como el menú "…" con el suyo.
    void ToggleHelp()
    {
        bool show = !_help.gameObject.activeSelf;
        _help.gameObject.SetActive(show);
        if (!show) return;
        var corners = new Vector3[4];
        _helpButton.GetWorldCorners(corners); // 3: abajo a la derecha
        Vector2 local = _canvas.InverseTransformPoint(corners[3]);
        _help.anchoredPosition = local + new Vector2(0f, -4f);
        _help.SetAsLastSibling();
        _tip.gameObject.SetActive(false);
        _tip.SetAsLastSibling();
    }

    // ---------- el menú "…" de la escena ----------

    void OpenSceneMenu()
    {
        if (_sceneMenu == null) BuildSceneMenu();
        bool open = !_sceneMenu.gameObject.activeSelf;
        _sceneBlocker.gameObject.SetActive(open);
        _sceneMenu.gameObject.SetActive(open);
        if (!open) return;
        var corners = new Vector3[4];
        _moreButton.GetWorldCorners(corners);
        Vector2 local = _canvas.InverseTransformPoint(corners[0]);
        _sceneMenu.anchoredPosition = local + new Vector2(0f, -4f);
        _sceneBlocker.SetAsLastSibling();
        _sceneMenu.SetAsLastSibling();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_sceneMenu); // si no, la primera vez mide 0 de alto un rato
        _tip.gameObject.SetActive(false);
    }

    void CloseSceneMenu()
    {
        if (_sceneMenu == null) return;
        _sceneMenu.gameObject.SetActive(false);
        _sceneBlocker.gameObject.SetActive(false);
    }

    void BuildSceneMenu()
    {
        // Un clic fuera del menú lo cierra.
        _sceneBlocker = NewRect("Fuera del menú", _canvas);
        _sceneBlocker.anchorMin = Vector2.zero;
        _sceneBlocker.anchorMax = Vector2.one;
        _sceneBlocker.offsetMin = _sceneBlocker.offsetMax = Vector2.zero;
        _sceneBlocker.gameObject.AddComponent<Image>().color = Clear;
        _sceneBlocker.gameObject.AddComponent<UnityEngine.UI.Button>().onClick.AddListener(CloseSceneMenu);

        _sceneMenu = NewRect("Menú de la escena", _canvas);
        _sceneMenu.anchorMin = _sceneMenu.anchorMax = new Vector2(0.5f, 0.5f);
        _sceneMenu.pivot = new Vector2(0f, 1f);
        _sceneMenu.sizeDelta = new Vector2(176f, 0f);
        _sceneMenu.gameObject.AddComponent<Image>().color = PanelColor;
        var layout = _sceneMenu.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.spacing = 1f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        _sceneMenu.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        MenuItem("Icons/New", () => UiText.Get("editor.new"), NewScene);
        MenuItem("Icons/Copy", () => UiText.Get("editor.copy"), CopyScene);
        // Borrar pide confirmación: el primer clic deja el menú abierto con "¿Seguro?".
        _deleteLabel = MenuItem("Icons/Delete", () => UiText.Get("editor.delete"), DeleteScene, () => DeleteArmed);
        MenuItem("Icons/Import", () => UiText.Get("editor.import"), Import);
        MenuItem("Icons/Export", () => UiText.Get("editor.export"), Export);

        // Empieza cerrado: OpenSceneMenu decide abrir o cerrar según esté. Recién hecho estaba activo, y el primer
        // clic lo cerraba en vez de abrirlo.
        _sceneBlocker.gameObject.SetActive(false);
        _sceneMenu.gameObject.SetActive(false);
    }

    Text MenuItem(string icon, Func<string> text, Action onClick, Func<bool> keepOpen = null)
    {
        var (frame, label) = Button(_sceneMenu, text, () =>
        {
            onClick();
            if (keepOpen == null || !keepOpen()) CloseSceneMenu();
        });
        frame.color = Clear;
        frame.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
        label.alignment = TextAnchor.MiddleLeft;
        label.rectTransform.offsetMin = new Vector2(30f, 0f);
        var picture = NewRect("Icono", frame.rectTransform);
        picture.anchorMin = picture.anchorMax = picture.pivot = new Vector2(0f, 0.5f);
        picture.anchoredPosition = new Vector2(8f, 0f);
        picture.sizeDelta = new Vector2(16f, 16f);
        var image = picture.gameObject.AddComponent<RawImage>();
        image.texture = Resources.Load<Texture2D>(icon);
        image.raycastTarget = false;
        return label;
    }

    // ---------- el aviso con el nombre de un botón ----------

    void BuildTip()
    {
        _tip = NewRect("Aviso", _canvas);
        _tip.anchorMin = _tip.anchorMax = new Vector2(0.5f, 0.5f);
        _tip.pivot = new Vector2(0.5f, 1f);
        _tip.gameObject.AddComponent<Image>().color = new Color(Background.r, Background.g, Background.b, 0.96f);
        _tipText = Label(_tip, "", 11, TextAnchor.MiddleCenter, TextColor);
        _tipText.horizontalOverflow = HorizontalWrapMode.Overflow;
        foreach (var graphic in _tip.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        _tip.gameObject.SetActive(false);
    }

    void Tip(RectTransform target, Func<string> text)
    {
        var hover = target.gameObject.AddComponent<PointerHover>();
        hover.entered = () =>
        {
            _tipText.text = text();
            float width = _tipText.preferredWidth + 16f;
            _tip.sizeDelta = new Vector2(width, 20f);
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            Vector2 local = _canvas.InverseTransformPoint((corners[0] + corners[3]) * 0.5f);
            float half = _canvas.rect.width * 0.5f - width * 0.5f - 4f;
            _tip.anchoredPosition = new Vector2(Mathf.Clamp(local.x, -half, half), local.y - 4f);
            _tip.gameObject.SetActive(true);
            _tip.SetAsLastSibling();
        };
        hover.exited = () => _tip.gameObject.SetActive(false);
    }

    // Avisa cuando el ratón entra en un elemento de la interfaz o sale de él.
    sealed class PointerHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action entered, exited;
        public void OnPointerEnter(PointerEventData eventData) => entered?.Invoke();
        public void OnPointerExit(PointerEventData eventData) => exited?.Invoke();
        void OnDisable() => exited?.Invoke(); // si el botón se esconde con el ratón encima
    }

    // Una pestaña de categoría: solo el texto, sin recuadro (así no se confunde con las piezas), y una raya menta
    // debajo cuando es la elegida.
    void CategoryTab(RectTransform tabs, string category)
    {
        var tab = NewRect(category, tabs);
        tab.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // para recibir el clic
        var label = Localized(Label(tab, "", 11, TextAnchor.MiddleCenter, MutedText), () => PieceCatalog.CategoryName(category));
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        float width = tabs.GetComponent<GridLayoutGroup>().cellSize.x - 4f;
        ShrinkToFit(label, width, 11);
        _shrunk.Add((label, width, 11));
        var underline = NewRect("Raya", tab);
        underline.anchorMin = Vector2.zero;
        underline.anchorMax = new Vector2(1f, 0f);
        underline.pivot = new Vector2(0.5f, 0f);
        underline.offsetMin = new Vector2(6f, 0f);
        underline.offsetMax = new Vector2(-6f, 2f);
        var line = underline.gameObject.AddComponent<Image>();
        line.color = Accent;
        line.raycastTarget = false;
        Hover(tab, () => ShowCategory(category));
        _categoryTabs.Add((label, line, category));
    }

    // La lista de piezas: dos columnas de tarjetas que se desplazan con la rueda (o arrastrando), entre `top` (desde
    // arriba del panel) y `bottom` (desde abajo), con una barra fina a la derecha.
    void PieceList(RectTransform panel, float top, float bottom)
    {
        var view = NewRect("Piezas", panel);
        view.anchorMin = Vector2.zero;
        view.anchorMax = Vector2.one;
        view.offsetMin = new Vector2(Pad, bottom);
        view.offsetMax = new Vector2(-Pad, top);
        view.gameObject.AddComponent<RectMask2D>();
        view.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // para recibir la rueda

        _pieceGrid = NewRect("Contenido", view);
        _pieceGrid.anchorMin = new Vector2(0f, 1f);
        _pieceGrid.anchorMax = new Vector2(1f, 1f);
        _pieceGrid.pivot = new Vector2(0.5f, 1f);
        _pieceGrid.offsetMin = Vector2.zero;
        _pieceGrid.offsetMax = new Vector2(-(ScrollbarWidth + ScrollbarGap), 0f);
        var grid = _pieceGrid.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(PieceCardWidth, PieceCardHeight);
        grid.spacing = new Vector2(Gap, Gap);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = PieceColumns;
        _pieceGrid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var track = NewRect("Barra", view);
        track.anchorMin = new Vector2(1f, 0f);
        track.anchorMax = Vector2.one;
        track.pivot = new Vector2(1f, 0.5f);
        track.offsetMin = new Vector2(-ScrollbarWidth, 0f);
        track.offsetMax = Vector2.zero;
        track.gameObject.AddComponent<Image>().color = Surface;
        var handle = NewRect("Tirador", track);
        handle.offsetMin = handle.offsetMax = Vector2.zero;
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = new Color(Accent.r, Accent.g, Accent.b, 0.6f);
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = handleImage;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = _pieceGrid;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    // Una fila de todo el ancho del panel bajo la anterior.
    static RectTransform Row(RectTransform panel, ref float y, float height)
    {
        var row = NewRect("Fila", panel);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = new Vector2(1f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.offsetMin = new Vector2(Pad, y - height);
        row.offsetMax = new Vector2(-Pad, y);
        y -= height + Gap;
        return row;
    }

    void Heading(RectTransform panel, ref float y, Func<string> text)
    {
        var label = Localized(Label(Row(panel, ref y, 16f), "", 11, TextAnchor.MiddleLeft, Accent, strong: true),
            () => text().ToUpperInvariant());
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
    }

    static RectTransform Grid(RectTransform panel, ref float y, int count, int columns, float rowHeight)
    {
        int rows = Mathf.CeilToInt(count / (float)columns);
        var rect = Row(panel, ref y, rows * rowHeight + (rows - 1) * Gap);
        var grid = rect.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2((PanelWidth - 2f * Pad - (columns - 1) * Gap) / columns, rowHeight);
        grid.spacing = new Vector2(Gap, Gap);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = columns;
        return rect;
    }

    (Image frame, Text label) Button(RectTransform parent, Func<string> text, Action onClick, bool localized = true, int size = 12)
    {
        var box = NewRect("Botón", parent);
        // Fuera de una rejilla, el botón ocupa todo su sitio.
        if (parent.GetComponent<GridLayoutGroup>() == null)
        {
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = box.offsetMax = Vector2.zero;
        }
        var frame = box.gameObject.AddComponent<Image>();
        frame.color = Surface;
        var hover = NewRect("Resalte", box);
        hover.anchorMin = Vector2.zero;
        hover.anchorMax = Vector2.one;
        hover.offsetMin = hover.offsetMax = Vector2.zero;
        var overlay = hover.gameObject.AddComponent<Image>();
        overlay.color = Accent;
        overlay.raycastTarget = false;
        var label = Label(box, "", size, TextAnchor.MiddleCenter, TextColor);
        if (localized) Localized(label, text);
        else label.text = text();
        // Los nombres largos ("Flowering bush", "Encuadre inicial", según el idioma) se encogen en vez de partirse.
        // (Best Fit no encoge un texto que desborda a lo ancho: se mide a mano.)
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (parent.GetComponent<GridLayoutGroup>() is GridLayoutGroup grid)
        {
            float width = grid.cellSize.x - 8f;
            ShrinkToFit(label, width, size);
            if (localized) _shrunk.Add((label, width, size));
        }

        var button = box.gameObject.AddComponent<UnityEngine.UI.Button>();
        button.targetGraphic = overlay;
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = new Color(1f, 1f, 1f, 0f);
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
        colors.pressedColor = new Color(1f, 1f, 1f, 0.26f);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => onClick());
        return (frame, label);
    }

    // El nombre de la escena: se guarda al terminar de escribir (Intro o clic fuera); Esc deja el de antes.
    InputField NameField(RectTransform row)
    {
        var box = NewRect("Nombre", row);
        box.anchorMin = Vector2.zero;
        box.anchorMax = Vector2.one;
        box.offsetMin = Vector2.zero;
        box.offsetMax = new Vector2(-26f, 0f);
        var frame = box.gameObject.AddComponent<Image>();
        frame.color = Surface;

        var text = Label(box, "", 14, TextAnchor.MiddleLeft, Accent, strong: true);
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.rectTransform.offsetMin = new Vector2(6f, 0f);
        text.rectTransform.offsetMax = new Vector2(-6f, 0f);
        var hint = Localized(Label(box, "", 13, TextAnchor.MiddleLeft, new Color(TextColor.r, TextColor.g, TextColor.b, 0.4f)),
            () => UiText.Get("editor.name_hint"));
        hint.rectTransform.offsetMin = new Vector2(6f, 0f);
        hint.rectTransform.offsetMax = new Vector2(-6f, 0f);

        var field = box.gameObject.AddComponent<InputField>();
        field.targetGraphic = frame;
        field.textComponent = text;
        field.placeholder = hint;
        field.characterLimit = MattePackage.MaxTitleLength;
        field.lineType = InputField.LineType.SingleLine;
        field.customCaretColor = true;
        field.caretColor = Accent;
        field.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.35f);
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = field.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        colors.selectedColor = Color.white;
        field.colors = colors;
        field.onEndEdit.AddListener(Rename);
        return field;
    }

    // Barra deslizante en la parte derecha de la fila (la izquierda es para su texto).
    // split: dónde empieza la barra (a la izquierda va su texto).
    Slider Slider(RectTransform row, float min, float max, Action<float> onChange, bool wholeNumbers = true, float split = 0.36f)
    {
        var area = NewRect("Barra", row);
        area.anchorMin = new Vector2(split, 0.3f);
        area.anchorMax = new Vector2(1f, 0.7f);
        area.offsetMin = new Vector2(0f, 0f);
        area.offsetMax = new Vector2(-6f, 0f);
        area.gameObject.AddComponent<Image>().color = Surface;

        var fillArea = NewRect("Relleno", area);
        fillArea.anchorMin = Vector2.zero;
        fillArea.anchorMax = Vector2.one;
        fillArea.offsetMin = fillArea.offsetMax = Vector2.zero;
        var fill = NewRect("Lleno", fillArea);
        fill.sizeDelta = Vector2.zero;
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(Accent.r, Accent.g, Accent.b, 0.55f);
        fillImage.raycastTarget = false;

        var handleArea = NewRect("Zona del tirador", area);
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = handleArea.offsetMax = Vector2.zero;
        var handle = NewRect("Tirador", handleArea);
        handle.sizeDelta = new Vector2(8f, 14f);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = Accent;

        var slider = area.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = wholeNumbers;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.onValueChanged.AddListener(value => onChange(value));
        return slider;
    }

    static void ShrinkToFit(Text label, float width, int size)
    {
        label.fontSize = size;
        while (label.fontSize > 7 && label.preferredWidth > width) label.fontSize--;
    }

    Text Localized(Text label, Func<string> text)
    {
        label.text = text();
        _texts.Add((label, text));
        return label;
    }

    Text Label(RectTransform parent, string text, int size, TextAnchor alignment, Color color, bool strong = false)
    {
        var rect = NewRect("Texto", parent);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(4f, 0f);
        rect.offsetMax = new Vector2(-4f, 0f);
        var label = rect.gameObject.AddComponent<Text>();
        label.font = strong ? _fontStrong : _font;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = color;
        label.raycastTarget = false;
        label.supportRichText = true;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.text = text;
        return label;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }
}
