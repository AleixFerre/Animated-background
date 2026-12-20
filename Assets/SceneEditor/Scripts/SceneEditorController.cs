using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>
/// Editor de escenas. Se abre desde el menú (Tab › "Editor de escenas") y edita la escena tal como sale por
/// la cámara virtual: piezas del catálogo (<see cref="PieceCatalog"/>) y la cámara del fondo.
///
/// Piezas
///   Clic                 elegir una (clic en el vacío: ninguna)      Esc     no elegir ninguna
///   Arrastrar la pieza   moverla a la misma distancia de la cámara
///   W / E / R            controles en pantalla para mover, girar o escalar (<see cref="SceneEditorGizmo"/>)
///   Rueda                acercarla / alejarla        Mayús + rueda   más grande / más pequeña
///   Supr                 borrarla                    Ctrl+D          duplicarla
/// Cámara (lo que se ve en la videollamada; se guarda con la escena)
///   Botón derecho        mirar alrededor; con él pulsado, W A S D / Q E para moverla (Mayús: más rápido)
///   Botón central        desplazarla                 Rueda sin pieza elegida: adelante / atrás
///   Panel                campo de visión y "Encuadre inicial"
/// Ctrl+Z / Ctrl+Y deshacer / rehacer, Ctrl+S guardar.
/// Exportar / Importar: la escena como archivo .matte (<see cref="MattePackage"/>), en SceneEditorController.Files.cs.
///
/// La persona sale oculta mientras se edita (botón "Persona" para verla); al salir vuelve como estaba.
///
/// La escena es un <see cref="SceneDoc"/> (solo datos). Se guarda como borrador en
/// persistentDataPath/Drafts/draft.json cada 10 s si ha cambiado, al salir y con Ctrl+S, y se vuelve a
/// abrir al entrar. Deshacer guarda una copia del JSON antes de cada cambio (hasta 100).
/// La barra de capacidad es lo que ocupa ese JSON frente a <see cref="SceneDoc.MaxBytes"/>: llena, no
/// deja añadir más piezas.
/// </summary>
public sealed partial class SceneEditorController : MonoBehaviour
{
    [SerializeField] PieceCatalog catalog;
    [SerializeField] Camera viewCamera;
    [Tooltip("La imagen de la escena en la ventana (Preview Canvas/Preview): ahí se hace clic.")]
    [SerializeField] RectTransform preview;

    const int UndoSteps = 100;
    const float AutosaveSeconds = 10f;
    // Varios pasos de rueda, de tecla o de arrastre seguidos son un solo paso de deshacer.
    const float GestureMergeSeconds = 0.6f;
    const float MinDistance = 3f, MaxDistance = 900f;
    const float MinScale = 0.05f, MaxScale = 50f;
    // Cámara: grados por píxel al mirar, metros por píxel al desplazar, m/s al volar y metros por paso de rueda.
    const float LookSpeed = 0.15f, PanSpeed = 0.05f, FlySpeed = 15f, DollyStep = 3f, FastFactor = 4f;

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

    // Arrastrar una pieza por su cuerpo.
    bool _dragging, _dragMoved;
    string _dragBefore;
    Plane _dragPlane;
    Vector3 _dragOffset;

    // Arrastrar un control en pantalla.
    SceneEditorGizmo _gizmo;
    string _gizmoBefore;
    bool _gizmoMoved;

    bool _personWasVisible;

    void Awake()
    {
        _root = new GameObject("Pieces").transform;
        BuildInterface();
        _gizmo = new SceneEditorGizmo(_canvas, ToCanvas);
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLanguageChanged;
    }

    void Start()
    {
        // La persona tapa justo lo que se está colocando: oculta mientras se edita.
        _personWasVisible = PersonCompositor.Visible;
        PersonCompositor.Visible = false;
        LoadDraft();
        Rebuild();
        ApplyCamera();
        RefreshCapacity();
    }

    void OnDestroy()
    {
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLanguageChanged;
        PersonCompositor.Visible = _personWasVisible;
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
            _gizmo.EndDrag();
            return;
        }
        HandleCamera();
        HandleMouse();
        HandleKeys();
    }

    void LateUpdate()
    {
        UpdateSelectionFrame();
        var mouse = Mouse.current;
        Vector2? pointer = mouse != null && ScreenToCanvas(mouse.position.ReadValue()) is Vector2 p ? p : null;
        _gizmo.Update(_selected >= 0 && !ControlMenu.IsOpen ? _pieces[_selected] : null, viewCamera, pointer);
        RefreshToggles();
    }

    void HandleMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        var screen = mouse.position.ReadValue();
        bool inView = ViewportPoint(screen, out var viewport);
        var ray = viewCamera.ViewportPointToRay(viewport);
        var canvasPoint = ScreenToCanvas(screen) ?? Vector2.zero;

        if (mouse.leftButton.wasPressedThisFrame && !overUi && inView)
        {
            if (_selected >= 0 && _gizmo.BeginDrag(_doc.pieces[_selected], ray, canvasPoint))
            {
                _gizmoBefore = _doc.ToJson();
                _gizmoMoved = false;
            }
            else
            {
                Select(Pick(viewport));
                if (_selected >= 0) BeginDrag(viewport);
            }
        }

        if (_gizmo.Dragging)
        {
            if (mouse.leftButton.isPressed)
            {
                var data = _doc.pieces[_selected];
                _gizmo.Drag(data, ray, canvasPoint);
                data.scale = Mathf.Clamp(data.scale, MinScale, MaxScale);
                data.Round();
                Apply(_selected);
                _gizmoMoved = true;
            }
            else
            {
                _gizmo.EndDrag();
                if (_gizmoMoved)
                {
                    Remember(_gizmoBefore);
                    Changed();
                }
            }
        }

        if (_dragging)
        {
            if (mouse.leftButton.isPressed) Drag(viewport);
            else EndDrag();
        }

        float scroll = mouse.scroll.ReadValue().y;
        if (!_dragging && !_gizmo.Dragging && !overUi && inView && Mathf.Abs(scroll) > 0.01f && !mouse.rightButton.isPressed)
        {
            float steps = Mathf.Sign(scroll);
            bool shift = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            if (_selected < 0) Dolly(steps * DollyStep * (shift ? FastFactor : 1f));
            else if (shift) Resize(Mathf.Pow(1.08f, steps));
            else Push(Mathf.Pow(0.92f, steps));
        }
    }

    void HandleKeys()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        // Con el botón derecho pulsado las letras mueven la cámara (HandleCamera).
        if (Mouse.current != null && Mouse.current.rightButton.isPressed) return;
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
        else if (!ctrl && keyboard.wKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Move);
        else if (!ctrl && keyboard.eKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Rotate);
        else if (!ctrl && keyboard.rKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Scale);
        else if (!ctrl && keyboard.pKey.wasPressedThisFrame) PersonCompositor.Visible = !PersonCompositor.Visible;
    }

    void SetMode(SceneEditorGizmo.Mode mode)
    {
        if (!_gizmo.Dragging) _gizmo.CurrentMode = mode;
    }

    // ---------- cámara ----------

    void HandleCamera()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        if (mouse == null || _dragging || _gizmo.Dragging) return;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool inView = ViewportPoint(mouse.position.ReadValue(), out _);
        var delta = mouse.delta.ReadValue();
        bool fast = keyboard != null && keyboard.shiftKey.isPressed;

        // Mirar (y volar) con el botón derecho; empieza solo si se pulsó sobre la escena.
        if (mouse.rightButton.wasPressedThisFrame) _looking = !overUi && inView;
        if (!mouse.rightButton.isPressed) _looking = false;
        if (_looking)
        {
            var move = Vector3.zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed) move += Vector3.forward;
                if (keyboard.sKey.isPressed) move += Vector3.back;
                if (keyboard.dKey.isPressed) move += Vector3.right;
                if (keyboard.aKey.isPressed) move += Vector3.left;
                if (keyboard.eKey.isPressed) move += Vector3.up;
                if (keyboard.qKey.isPressed) move += Vector3.down;
            }
            if (delta.sqrMagnitude > 0f || move.sqrMagnitude > 0f)
                EditCamera(camera =>
                {
                    float pitch = Mathf.Clamp(SignedAngle(camera.rotation.x) - delta.y * LookSpeed, -89f, 89f);
                    float yaw = camera.rotation.y + delta.x * LookSpeed;
                    camera.rotation = new Vector3(pitch, yaw, 0f);
                    camera.position += Quaternion.Euler(camera.rotation) * move *
                                       (FlySpeed * (fast ? FastFactor : 1f) * Time.unscaledDeltaTime);
                });
        }

        // Desplazar con el botón central.
        if (mouse.middleButton.wasPressedThisFrame) _panning = !overUi && inView;
        if (!mouse.middleButton.isPressed) _panning = false;
        if (_panning && delta.sqrMagnitude > 0f)
            EditCamera(camera =>
            {
                var rotation = Quaternion.Euler(camera.rotation);
                camera.position -= (rotation * Vector3.right * delta.x + rotation * Vector3.up * delta.y) *
                                   (PanSpeed * (fast ? FastFactor : 1f));
            });
    }

    bool _looking, _panning;

    void Dolly(float metres) =>
        EditCamera(camera => camera.position += Quaternion.Euler(camera.rotation) * Vector3.forward * metres);

    void SetFov(float fov)
    {
        if (Mathf.Abs(fov - _doc.camera.fov) < 0.05f) return;
        EditCamera(camera => camera.fov = fov);
    }

    void ResetCamera() => EditCamera(camera =>
    {
        camera.position = Vector3.zero;
        camera.rotation = Vector3.zero;
        camera.fov = SceneCamera.DefaultFov;
    }, "camera-reset");

    void EditCamera(Action<SceneCamera> change, string gesture = "camera")
    {
        if (gesture != _gesture || Time.unscaledTime - _gestureAt > GestureMergeSeconds) Remember(_doc.ToJson());
        _gesture = gesture;
        _gestureAt = Time.unscaledTime;
        change(_doc.camera);
        _doc.camera.Round();
        ApplyCamera();
        Changed();
    }

    void ApplyCamera()
    {
        viewCamera.transform.SetPositionAndRotation(_doc.camera.position, Quaternion.Euler(_doc.camera.rotation));
        viewCamera.fieldOfView = _doc.camera.fov;
        RefreshFov();
    }

    static float SignedAngle(float degrees) => degrees > 180f ? degrees - 360f : degrees;

    // ---------- elegir ----------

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

    // ---------- cambios en piezas ----------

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
        _gizmo.EndDrag();
        _gesture = null;
        if (from.Count == 0) return;
        to.Add(_doc.ToJson());
        var doc = SceneDoc.FromJson(from[^1]);
        from.RemoveAt(from.Count - 1);
        if (doc == null) return;
        int selected = _selected;
        _doc = doc;
        Rebuild();
        ApplyCamera();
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
}
