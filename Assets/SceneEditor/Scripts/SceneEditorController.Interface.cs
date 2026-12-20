using System;
using System.Collections.Generic;
using UnityEngine;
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
    const int PieceColumns = 2, PieceRows = 5;

    Font _font, _fontStrong;
    RectTransform _canvas, _selection, _pieceGrid, _help;
    Image _capacityFill;
    Text _capacityText, _fovText, _deleteLabel;
    Slider _fovSlider;
    InputField _nameField;
    string _category;
    readonly List<(Text label, Func<string> text)> _texts = new();
    // Botones que se pintan en menta mientras su opción está activa.
    readonly List<(Image frame, Text label, Func<bool> on)> _toggles = new();
    // Textos de botón que se encogen para caber en su ancho (se vuelven a medir al cambiar de idioma).
    readonly List<(Text label, float width, int size)> _shrunk = new();

    // ---------- de la escena al lienzo ----------

    // Un punto del mundo en el lienzo del editor; null si queda detrás de la cámara.
    Vector2? ToCanvas(Vector3 world)
    {
        var viewport = viewCamera.WorldToViewportPoint(world);
        if (viewport.z <= 0f) return null;
        var corners = new Vector3[4];
        preview.GetWorldCorners(corners);
        // Del punto en la cámara (0..1) a la imagen de la ventana y de ahí al lienzo.
        var screen = Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], viewport.x),
            Vector3.Lerp(corners[1], corners[2], viewport.x), viewport.y);
        return ScreenToCanvas(screen);
    }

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
        _capacityText.text = UiText.Get("editor.capacity", Mathf.CeilToInt(used * 100f));
    }

    void RefreshFov()
    {
        if (_fovSlider == null) return;
        _fovSlider.SetValueWithoutNotify(_doc.camera.fov);
        _fovText.text = UiText.Get("editor.fov", Mathf.RoundToInt(_doc.camera.fov));
    }

    void RefreshToggles()
    {
        foreach (var (frame, label, on) in _toggles)
        {
            bool active = on();
            frame.color = active ? Accent : Surface;
            label.color = active ? Background : TextColor;
        }
        string delete = UiText.Get(DeleteArmed ? "editor.confirm" : "editor.delete");
        if (_deleteLabel.text != delete) _deleteLabel.text = delete;
    }

    void RefreshName()
    {
        if (_nameField != null && !_nameField.isFocused) _nameField.SetTextWithoutNotify(Title);
    }

    void ShowCategory(string category)
    {
        _category = category;
        foreach (Transform child in _pieceGrid) Destroy(child.gameObject);
        if (catalog == null) return;
        foreach (var piece in catalog.pieces)
        {
            if (PieceCatalog.Category(piece) != category) continue;
            var captured = piece;
            Button(_pieceGrid, () => PieceCatalog.DisplayName(captured), () => Add(captured), localized: false);
        }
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

        // Panel a la izquierda, de arriba abajo.
        var panel = NewRect("Panel", _canvas);
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 0.5f);
        panel.offsetMin = Vector2.zero;
        panel.offsetMax = new Vector2(PanelWidth, 0f);
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        float y = -Pad;
        // El nombre de la escena (se cambia escribiendo) y la ayuda.
        var title = Row(panel, ref y, 24f);
        _nameField = NameField(title);
        var helpButton = NewRect("Ayuda", title);
        helpButton.anchorMin = helpButton.anchorMax = helpButton.pivot = new Vector2(1f, 0.5f);
        helpButton.sizeDelta = new Vector2(22f, 22f);
        Toggle(helpButton, () => "?", () => _help.gameObject.SetActive(!_help.gameObject.activeSelf), () => _help.gameObject.activeSelf);

        // Barra de capacidad.
        _capacityText = Label(Row(panel, ref y, 16f), "", 12, TextAnchor.MiddleLeft, TextColor);
        var bar = Row(panel, ref y, 6f);
        bar.gameObject.AddComponent<Image>().color = Surface;
        var fill = NewRect("Lleno", bar);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        _capacityFill = fill.gameObject.AddComponent<Image>();
        _capacityFill.raycastTarget = false;

        // Piezas: pestañas por categoría y las piezas de la elegida.
        y -= 6f;
        Heading(panel, ref y, () => UiText.Get("editor.pieces"));
        if (catalog != null && catalog.categories.Length > 0)
        {
            var tabs = Grid(panel, ref y, catalog.categories.Length, 4, 20f);
            foreach (var category in catalog.categories)
            {
                var captured = category;
                Toggle(tabs, () => PieceCatalog.CategoryName(captured), () => ShowCategory(captured), () => _category == captured, 10);
            }
        }
        _pieceGrid = Grid(panel, ref y, PieceColumns * PieceRows, PieceColumns, RowHeight);
        if (catalog != null && catalog.categories.Length > 0) ShowCategory(catalog.categories[0]);

        // Controles en pantalla.
        y -= 6f;
        var modes = Grid(panel, ref y, 3, 3, RowHeight);
        Toggle(modes, () => UiText.Get("editor.move") + "  <b>W</b>", () => SetMode(SceneEditorGizmo.Mode.Move),
            () => _gizmo.CurrentMode == SceneEditorGizmo.Mode.Move);
        Toggle(modes, () => UiText.Get("editor.rotate") + "  <b>E</b>", () => SetMode(SceneEditorGizmo.Mode.Rotate),
            () => _gizmo.CurrentMode == SceneEditorGizmo.Mode.Rotate);
        Toggle(modes, () => UiText.Get("editor.scale") + "  <b>R</b>", () => SetMode(SceneEditorGizmo.Mode.Scale),
            () => _gizmo.CurrentMode == SceneEditorGizmo.Mode.Scale);

        // Cámara: campo de visión, volver al encuadre de siempre y la persona.
        y -= 6f;
        Heading(panel, ref y, () => UiText.Get("editor.camera"));
        var fovRow = Row(panel, ref y, 18f);
        var fovLabel = NewRect("Campo de visión", fovRow);
        fovLabel.anchorMin = Vector2.zero;
        fovLabel.anchorMax = new Vector2(0.34f, 1f);
        fovLabel.offsetMin = fovLabel.offsetMax = Vector2.zero;
        _fovText = Label(fovLabel, "", 12, TextAnchor.MiddleLeft, TextColor);
        _fovSlider = Slider(fovRow, SceneCamera.MinFov, SceneCamera.MaxFov, SetFov);
        var cameraRow = Grid(panel, ref y, 3, 3, RowHeight);
        Button(cameraRow, () => UiText.Get("editor.reset_camera"), ResetCamera);
        Toggle(cameraRow, () => UiText.Get("editor.person") + "  <b>P</b>", () => PersonCompositor.Visible = !PersonCompositor.Visible,
            () => PersonCompositor.Visible);
        Toggle(cameraRow, () => UiText.Get("editor.animate"), () => PieceAnimator.Paused = !PieceAnimator.Paused,
            () => !PieceAnimator.Paused);

        // La escena: deshacer, guardar, nueva, copia, borrar, archivos .matte y salir. (Duplicar y borrar una
        // pieza están en el panel de la derecha, el de la pieza elegida.)
        y -= 6f;
        Heading(panel, ref y, () => UiText.Get("editor.scene"));
        var actions = Grid(panel, ref y, 9, 3, RowHeight);
        Button(actions, () => UiText.Get("editor.undo"), Undo);
        Button(actions, () => UiText.Get("editor.redo"), Redo);
        Button(actions, () => UiText.Get("editor.save"), Save);
        Button(actions, () => UiText.Get("editor.new"), NewScene);
        Button(actions, () => UiText.Get("editor.copy"), CopyScene);
        _deleteLabel = Button(actions, () => UiText.Get("editor.delete"), DeleteScene).label;
        Button(actions, () => UiText.Get("editor.import"), Import);
        Button(actions, () => UiText.Get("editor.export"), Export);
        Button(actions, () => UiText.Get("editor.exit"), Exit);

        BuildInspector();

        // Ayuda: las teclas, al lado del panel, con el botón "?".
        _help = NewRect("Teclas", _canvas);
        _help.anchorMin = _help.anchorMax = _help.pivot = new Vector2(0f, 1f);
        _help.anchoredPosition = new Vector2(PanelWidth + 8f, -Pad);
        _help.sizeDelta = new Vector2(300f, 178f);
        _help.gameObject.AddComponent<Image>().color = PanelColor;
        var helpText = Localized(Label(_help, "", 11, TextAnchor.UpperLeft, TextColor), () => UiText.Get("editor.controls"));
        helpText.rectTransform.offsetMin = new Vector2(Pad, Pad);
        helpText.rectTransform.offsetMax = new Vector2(-Pad, -Pad);
        helpText.lineSpacing = 1.15f;
        _help.gameObject.SetActive(false);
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

    // Un botón que se pinta en menta mientras `on` diga que su opción está activa.
    void Toggle(RectTransform parent, Func<string> text, Action onClick, Func<bool> on, int size = 12)
    {
        var (frame, label) = Button(parent, text, onClick, size: size);
        _toggles.Add((frame, label, on));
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
