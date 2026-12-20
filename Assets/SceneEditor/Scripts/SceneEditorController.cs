using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>
/// Editor de escenas, primera versión. Se abre desde el menú (Tab › "Editor de escenas") y edita la escena
/// tal como sale por la cámara virtual: la cámara no se mueve, se colocan piezas del catálogo
/// (<see cref="PieceCatalog"/>) delante de ella.
///
///   Clic                 elegir una pieza (clic en el vacío: ninguna)
///   Arrastrar            moverla (a la misma distancia de la cámara)
///   Rueda                acercarla / alejarla        Mayús + rueda   más grande / más pequeña
///   Q / E                girarla                     Supr            borrarla
///   Ctrl+D               duplicarla                  Ctrl+Z / Ctrl+Y deshacer / rehacer
///   Ctrl+S               guardar                     Esc             no elegir ninguna
///
/// La escena es un <see cref="SceneDoc"/> (solo datos). Se guarda como borrador en
/// persistentDataPath/Drafts/draft.json cada 10 s si ha cambiado, al salir y con Ctrl+S, y se vuelve a
/// abrir al entrar. Deshacer guarda una copia del JSON antes de cada cambio (hasta 100).
/// La barra de capacidad es lo que ocupa ese JSON frente a <see cref="SceneDoc.MaxBytes"/>: llena, no
/// deja añadir más piezas.
/// </summary>
public sealed class SceneEditorController : MonoBehaviour
{
    [SerializeField] PieceCatalog catalog;
    [SerializeField] Camera viewCamera;
    [Tooltip("La imagen de la escena en la ventana (Preview Canvas/Preview): ahí se hace clic.")]
    [SerializeField] RectTransform preview;

    const int UndoSteps = 100;
    const float AutosaveSeconds = 10f;
    // Varios pasos de rueda o de tecla seguidos son un solo paso de deshacer.
    const float GestureMergeSeconds = 0.6f;
    const float MinDistance = 3f, MaxDistance = 900f;
    const float MinScale = 0.05f, MaxScale = 50f;
    const float TurnDegrees = 15f;

    // Colores de la marca (los mismos que ControlMenu).
    static readonly Color Background = new Color32(0x14, 0x16, 0x1B, 0xFF);
    static readonly Color Surface = new Color32(0x1E, 0x20, 0x27, 0xFF);
    static readonly Color Accent = new Color32(0x8F, 0xF0, 0xC8, 0xFF);
    static readonly Color TextColor = new Color32(0xE8, 0xE6, 0xE3, 0xFF);
    static readonly Color PanelColor = new(Background.r, Background.g, Background.b, 0.88f);
    static readonly Color FullColor = new Color32(0xF0, 0x8F, 0x8F, 0xFF);

    static string DraftPath => Path.Combine(Application.persistentDataPath, "Drafts", "draft.json");

    SceneDoc _doc = new();
    Transform _root;
    readonly List<Transform> _pieces = new();
    readonly List<string> _undo = new(), _redo = new();
    int _selected = -1;
    bool _dirty;
    float _autosaveAt;
    string _gesture;
    float _gestureAt;

    bool _dragging, _dragMoved;
    string _dragBefore;
    Plane _dragPlane;
    Vector3 _dragOffset;

    Font _font, _fontStrong;
    RectTransform _canvas, _selection;
    Image _capacityFill;
    Text _capacityText;
    readonly List<(Text label, Func<string> text)> _texts = new();

    void Awake()
    {
        _font = Resources.Load<Font>("Fonts/Inter-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _fontStrong = Resources.Load<Font>("Fonts/Inter-SemiBold") ?? _font;
        _root = new GameObject("Pieces").transform;
        BuildInterface();
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLanguageChanged;
    }

    void Start()
    {
        LoadDraft();
        Rebuild();
        RefreshCapacity();
    }

    void OnDestroy()
    {
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLanguageChanged;
        if (_dirty) SaveDraft();
    }

    void OnApplicationQuit()
    {
        if (_dirty) SaveDraft();
    }

    void OnLanguageChanged(Locale locale)
    {
        foreach (var (label, text) in _texts) label.text = text();
        RefreshCapacity();
    }

    // ---------- entrada ----------

    void Update()
    {
        if (_dirty && Time.unscaledTime >= _autosaveAt) SaveDraft();
        if (ControlMenu.IsOpen)
        {
            _dragging = false;
            return;
        }
        HandleMouse();
        HandleKeys();
    }

    void LateUpdate() => UpdateSelectionFrame();

    void HandleMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool inView = ViewportPoint(mouse.position.ReadValue(), out var viewport);

        if (mouse.leftButton.wasPressedThisFrame && !overUi && inView)
        {
            Select(Pick(viewport));
            if (_selected >= 0) BeginDrag(viewport);
        }
        if (_dragging)
        {
            if (mouse.leftButton.isPressed) Drag(viewport);
            else EndDrag();
        }

        float scroll = mouse.scroll.ReadValue().y;
        if (_selected >= 0 && !_dragging && !overUi && inView && Mathf.Abs(scroll) > 0.01f)
        {
            float steps = Mathf.Sign(scroll);
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.shiftKey.isPressed) Resize(Mathf.Pow(1.08f, steps));
            else Push(Mathf.Pow(0.92f, steps));
        }
    }

    void HandleKeys()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        bool ctrl = keyboard.ctrlKey.isPressed;

        if (ctrl && keyboard.zKey.wasPressedThisFrame)
        {
            if (keyboard.shiftKey.isPressed) Redo();
            else Undo();
        }
        else if (ctrl && keyboard.yKey.wasPressedThisFrame) Redo();
        else if (ctrl && keyboard.sKey.wasPressedThisFrame) Save();
        else if (ctrl && keyboard.dKey.wasPressedThisFrame) Duplicate();
        else if (keyboard.deleteKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame) Delete();
        else if (keyboard.escapeKey.wasPressedThisFrame) Select(-1);
        else if (!ctrl && keyboard.qKey.wasPressedThisFrame) Turn(-TurnDegrees);
        else if (!ctrl && keyboard.eKey.wasPressedThisFrame) Turn(TurnDegrees);
    }

    // El ratón sobre la imagen de la escena, en coordenadas de la cámara (0..1). False si está fuera.
    bool ViewportPoint(Vector2 screen, out Vector2 viewport)
    {
        viewport = default;
        if (preview == null ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(preview, screen, null, out var local)) return false;
        var rect = preview.rect;
        viewport = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
        return viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    // La pieza más cercana bajo ese punto: la primera caja (de sus mallas) que corta el rayo.
    int Pick(Vector2 viewport)
    {
        var ray = viewCamera.ViewportPointToRay(viewport);
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < _pieces.Count; i++)
        {
            foreach (var renderer in _pieces[i].GetComponentsInChildren<Renderer>())
            {
                if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue; // ni partículas ni rocío
                if (!renderer.bounds.IntersectRay(ray, out float distance) || distance >= bestDistance) continue;
                bestDistance = distance;
                best = i;
            }
        }
        return best;
    }

    // ---------- cambios ----------

    void BeginDrag(Vector2 viewport)
    {
        var piece = _pieces[_selected];
        _dragPlane = new Plane(-viewCamera.transform.forward, piece.position);
        var ray = viewCamera.ViewportPointToRay(viewport);
        if (!_dragPlane.Raycast(ray, out float enter)) return;
        _dragOffset = piece.position - ray.GetPoint(enter);
        _dragBefore = _doc.ToJson();
        _dragging = true;
        _dragMoved = false;
    }

    void Drag(Vector2 viewport)
    {
        var ray = viewCamera.ViewportPointToRay(viewport);
        if (!_dragPlane.Raycast(ray, out float enter)) return;
        var data = _doc.pieces[_selected];
        var position = ray.GetPoint(enter) + _dragOffset;
        if ((position - data.position).sqrMagnitude < 1e-6f) return;
        data.position = position;
        data.Round();
        Apply(_selected);
        _dragMoved = true;
    }

    void EndDrag()
    {
        _dragging = false;
        if (!_dragMoved) return;
        Remember(_dragBefore);
        Changed();
    }

    // Acerca (factor < 1) o aleja la pieza por la línea que va de la cámara a ella: sigue en el mismo
    // sitio de la imagen y se ve más grande o más pequeña.
    void Push(float factor)
    {
        var data = _doc.pieces[_selected];
        var eye = viewCamera.transform.position;
        var offset = data.position - eye;
        float distance = Mathf.Clamp(offset.magnitude * factor, MinDistance, MaxDistance);
        Edit("push", () => data.position = eye + offset.normalized * distance);
    }

    void Resize(float factor)
    {
        var data = _doc.pieces[_selected];
        Edit("resize", () => data.scale = Mathf.Clamp(data.scale * factor, MinScale, MaxScale));
    }

    void Turn(float degrees)
    {
        if (_selected < 0) return;
        var data = _doc.pieces[_selected];
        Edit("turn", () => data.rotation.y += degrees);
    }

    // Un cambio en la pieza elegida; los seguidos del mismo tipo son un solo paso de deshacer.
    void Edit(string gesture, Action change)
    {
        if (gesture != _gesture || Time.unscaledTime - _gestureAt > GestureMergeSeconds) Remember(_doc.ToJson());
        _gesture = gesture;
        _gestureAt = Time.unscaledTime;
        change();
        _doc.pieces[_selected].Round();
        Apply(_selected);
        Changed();
    }

    void Add(PieceCatalog.Piece piece)
    {
        var eye = viewCamera.transform;
        var data = new ScenePiece
        {
            piece = piece.id,
            position = eye.position + eye.forward * piece.distance,
            rotation = piece.rotation,
            scale = piece.scale,
        };
        data.Round();
        Insert(data);
    }

    void Duplicate()
    {
        if (_selected < 0) return;
        var copy = _doc.pieces[_selected].Clone();
        // Un poco a la derecha, para que se vea que hay dos.
        float distance = Vector3.Distance(copy.position, viewCamera.transform.position);
        copy.position += viewCamera.transform.right * (distance * 0.08f);
        copy.Round();
        Insert(copy);
    }

    void Insert(ScenePiece data)
    {
        string before = _doc.ToJson();
        _doc.pieces.Add(data);
        if (_doc.pieces.Count > SceneDoc.MaxPieces || _doc.SizeBytes > SceneDoc.MaxBytes)
        {
            _doc.pieces.RemoveAt(_doc.pieces.Count - 1);
            ControlMenu.Toast(UiText.Get("editor.full"));
            return;
        }
        Remember(before);
        _pieces.Add(Spawn(data));
        Select(_pieces.Count - 1);
        Changed();
    }

    void Delete()
    {
        if (_selected < 0) return;
        Remember(_doc.ToJson());
        _doc.pieces.RemoveAt(_selected);
        Destroy(_pieces[_selected].gameObject);
        _pieces.RemoveAt(_selected);
        Select(-1);
        Changed();
    }

    void Changed()
    {
        if (!_dirty) _autosaveAt = Time.unscaledTime + AutosaveSeconds;
        _dirty = true;
        RefreshCapacity();
    }

    // ---------- deshacer ----------

    void Remember(string before)
    {
        _undo.Add(before);
        if (_undo.Count > UndoSteps) _undo.RemoveAt(0);
        _redo.Clear();
        _gesture = null;
    }

    void Undo() => Restore(_undo, _redo);
    void Redo() => Restore(_redo, _undo);

    void Restore(List<string> from, List<string> to)
    {
        _dragging = false;
        _gesture = null;
        if (from.Count == 0) return;
        to.Add(_doc.ToJson());
        var doc = SceneDoc.FromJson(from[^1]);
        from.RemoveAt(from.Count - 1);
        if (doc == null) return;
        int selected = _selected;
        _doc = doc;
        Rebuild();
        Select(selected < _pieces.Count ? selected : -1);
        Changed();
    }

    // ---------- piezas en la escena ----------

    void Rebuild()
    {
        foreach (var piece in _pieces) Destroy(piece.gameObject);
        _pieces.Clear();
        foreach (var data in _doc.pieces) _pieces.Add(Spawn(data));
        Select(-1);
    }

    // Cada pieza va en un objeto propio con la posición, el giro y el tamaño del documento; el prefab va
    // dentro, en su sitio, así lo que se mueva solo (las islas flotan) se mueve alrededor de ese punto.
    Transform Spawn(ScenePiece data)
    {
        var holder = new GameObject(data.piece).transform;
        holder.SetParent(_root, false);
        var definition = catalog != null ? catalog.Find(data.piece) : null;
        if (definition?.prefab != null)
        {
            var model = Instantiate(definition.prefab, holder, false).transform;
            model.localPosition = Vector3.zero;
        }
        else Debug.LogWarning($"SceneEditor: pieza desconocida '{data.piece}'");
        Place(holder, data);
        return holder;
    }

    void Apply(int index) => Place(_pieces[index], _doc.pieces[index]);

    static void Place(Transform holder, ScenePiece data)
    {
        holder.SetLocalPositionAndRotation(data.position, Quaternion.Euler(data.rotation));
        holder.localScale = Vector3.one * data.scale;
    }

    void Select(int index)
    {
        _selected = index >= 0 && index < _pieces.Count ? index : -1;
        _gesture = null;
    }

    // ---------- borrador ----------

    void LoadDraft()
    {
        _doc = new SceneDoc();
        if (!File.Exists(DraftPath)) return;
        var doc = SceneDoc.FromJson(File.ReadAllText(DraftPath));
        if (doc == null)
        {
            // No se pisa: se aparta para poder mirarlo y se empieza uno nuevo.
            File.Copy(DraftPath, Path.ChangeExtension(DraftPath, ".unreadable.json"), true);
            ControlMenu.Toast(UiText.Get("editor.load_failed"));
            return;
        }
        if (catalog != null) doc.pieces.RemoveAll(p => catalog.Find(p.piece) == null);
        _doc = doc;
    }

    void SaveDraft()
    {
        _dirty = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DraftPath)!);
            // Primero a un archivo aparte y luego se cambia: si se corta a medias, el borrador anterior sigue bien.
            string temporary = DraftPath + ".tmp";
            File.WriteAllText(temporary, _doc.ToJson());
            if (File.Exists(DraftPath)) File.Replace(temporary, DraftPath, null);
            else File.Move(temporary, DraftPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo guardar el borrador: {e.Message}");
        }
    }

    void Save()
    {
        SaveDraft();
        ControlMenu.Toast(UiText.Get("editor.saved"));
    }

    void Exit()
    {
        SaveDraft();
        SceneSwitcher.ExitEditor();
    }

    // ---------- interfaz ----------

    void RefreshCapacity()
    {
        if (_capacityFill == null) return;
        float used = Mathf.Clamp01((float)_doc.SizeBytes / SceneDoc.MaxBytes);
        _capacityFill.rectTransform.anchorMax = new Vector2(used, 1f);
        _capacityFill.color = used >= 0.95f ? FullColor : Accent;
        _capacityText.text = UiText.Get("editor.capacity", Mathf.CeilToInt(used * 100f));
    }

    // Recuadro menta alrededor de la pieza elegida (en la ventana, no en la videollamada).
    void UpdateSelectionFrame()
    {
        Vector2 min = default, max = default;
        bool show = _selected >= 0 && !ControlMenu.IsOpen && ScreenRect(_pieces[_selected], out min, out max);
        _selection.gameObject.SetActive(show);
        if (!show) return;
        _selection.anchoredPosition = min;
        _selection.sizeDelta = max - min;
    }

    // Lo que ocupa la pieza en el lienzo del editor (las esquinas de la caja de sus mallas, proyectadas).
    bool ScreenRect(Transform piece, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);
        bool any = false;
        var corners = new Vector3[4];
        preview.GetWorldCorners(corners);
        foreach (var renderer in piece.GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
            var b = renderer.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                var viewport = viewCamera.WorldToViewportPoint(corner);
                if (viewport.z <= 0f) continue;
                // Del punto en la cámara (0..1) a la imagen de la ventana y de ahí al lienzo del editor.
                var screen = Vector3.Lerp(Vector3.Lerp(corners[0], corners[3], viewport.x),
                    Vector3.Lerp(corners[1], corners[2], viewport.x), viewport.y);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvas, screen, null, out var local)) continue;
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
                any = true;
            }
        }
        return any;
    }

    // Medidas en la resolución de referencia (960×540), como el menú.
    const float PanelWidth = 212f, Pad = 10f, RowHeight = 24f, Gap = 4f;

    void BuildInterface()
    {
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
            line.sizeDelta = vertical ? new Vector2(2f, 0f) : new Vector2(0f, 2f);
            var image = line.gameObject.AddComponent<Image>();
            image.color = Accent;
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
        Localized(Label(Row(panel, ref y, 22f), "", 15, TextAnchor.MiddleLeft, Accent, strong: true),
            () => UiText.Get("menu.scene_editor"));

        // Barra de capacidad.
        _capacityText = Label(Row(panel, ref y, 18f), "", 12, TextAnchor.MiddleLeft, TextColor);
        var bar = Row(panel, ref y, 8f);
        bar.gameObject.AddComponent<Image>().color = Surface;
        var fill = NewRect("Lleno", bar);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        _capacityFill = fill.gameObject.AddComponent<Image>();
        _capacityFill.raycastTarget = false;

        y -= 8f;
        Heading(panel, ref y, () => UiText.Get("editor.pieces"));
        if (catalog != null)
        {
            var grid = Grid(panel, ref y, catalog.pieces.Length, 2);
            foreach (var piece in catalog.pieces)
            {
                var captured = piece;
                Button(grid, () => PieceCatalog.DisplayName(captured), () => Add(captured));
            }
        }

        y -= 8f;
        var actions = Grid(panel, ref y, 6, 3);
        Button(actions, () => UiText.Get("editor.undo"), Undo);
        Button(actions, () => UiText.Get("editor.redo"), Redo);
        Button(actions, () => UiText.Get("editor.duplicate"), Duplicate);
        Button(actions, () => UiText.Get("editor.delete"), Delete);
        Button(actions, () => UiText.Get("editor.save"), Save);
        Button(actions, () => UiText.Get("editor.exit"), Exit);

        // Teclas, abajo del panel.
        var help = NewRect("Teclas", panel);
        help.anchorMin = Vector2.zero;
        help.anchorMax = new Vector2(1f, 0f);
        help.pivot = new Vector2(0.5f, 0f);
        help.offsetMin = new Vector2(Pad, Pad);
        help.offsetMax = new Vector2(-Pad, Pad + 96f);
        var helpText = Localized(Label(help, "", 11, TextAnchor.LowerLeft, TextColor), () => UiText.Get("editor.help"));
        helpText.rectTransform.offsetMin = helpText.rectTransform.offsetMax = Vector2.zero;
        helpText.lineSpacing = 1.15f;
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
        var label = Localized(Label(Row(panel, ref y, 18f), "", 11, TextAnchor.MiddleLeft, Accent, strong: true),
            () => text().ToUpperInvariant());
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
    }

    static RectTransform Grid(RectTransform panel, ref float y, int count, int columns)
    {
        int rows = Mathf.CeilToInt(count / (float)columns);
        var rect = Row(panel, ref y, rows * RowHeight + (rows - 1) * Gap);
        var grid = rect.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2((PanelWidth - 2f * Pad - (columns - 1) * Gap) / columns, RowHeight);
        grid.spacing = new Vector2(Gap, Gap);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = columns;
        return rect;
    }

    void Button(RectTransform parent, Func<string> text, Action onClick)
    {
        var box = NewRect("Botón", parent);
        box.gameObject.AddComponent<Image>().color = Surface;
        var hover = NewRect("Resalte", box);
        hover.anchorMin = Vector2.zero;
        hover.anchorMax = Vector2.one;
        hover.offsetMin = hover.offsetMax = Vector2.zero;
        var overlay = hover.gameObject.AddComponent<Image>();
        overlay.color = Accent;
        overlay.raycastTarget = false;
        var label = Localized(Label(box, "", 12, TextAnchor.MiddleCenter, TextColor), text);
        // Los nombres largos ("Flowering bush", según el idioma) se encogen en vez de partirse.
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 8;
        label.resizeTextMaxSize = 12;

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
