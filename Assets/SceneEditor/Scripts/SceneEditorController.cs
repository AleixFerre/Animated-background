using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>
/// Editor de escenas. Se abre desde el menú (Tab › "Editor de escenas", o "Editar" en una de "Mis escenas") y
/// edita una escena de "Mis escenas" (<see cref="MyScenes"/>) tal como sale por la cámara virtual: piezas del
/// catálogo (<see cref="PieceCatalog"/>) con sus animaciones (<see cref="PieceAnimations"/>, en el panel de la
/// derecha al elegir una pieza) y la cámara del fondo.
///
/// La misma escena de Unity enseña una de "Mis escenas" como fondo (<see cref="SceneSwitcher.PlayUserScene"/>):
/// entonces solo construye las piezas y pone la cámara; ni panel ni teclas.
///
/// Piezas
///   Clic                 elegir una (clic en el vacío: ninguna)      Esc     no elegir ninguna
///   Arrastrar la pieza   moverla a la misma distancia de la cámara
///   W / E / R            controles en pantalla para mover, girar o escalar (<see cref="SceneEditorGizmo"/>)
///   Supr                 borrarla                    Ctrl+D          duplicarla
/// Cámara (lo que se ve en la videollamada; se guarda con la escena)
///   Botón derecho        mirar alrededor; con él pulsado, W A S D / Q E para moverla (Mayús: más rápido)
///   Botón central        desplazarla                 Rueda           adelante / atrás (Mayús: más)
///   F                    acercarla a la pieza elegida (sin pieza, nada)
///   Panel                campo de visión y "Encuadre inicial"
/// Ctrl+Z / Ctrl+Y deshacer / rehacer, Ctrl+S guardar.
/// Exportar / Importar: la escena como archivo .matte (<see cref="MattePackage"/>), en SceneEditorController.Files.cs.
///
/// La persona sale oculta mientras se edita (botón "Persona" para verla); al salir vuelve como estaba.
///
/// La escena es un <see cref="SceneDoc"/> (solo datos). Se guarda en "Mis escenas", con su miniatura, cada 10 s si
/// ha cambiado, al salir y con Ctrl+S. Deshacer guarda una copia del JSON antes de cada cambio (hasta 100).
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
    const float MinScale = 0.05f, MaxScale = 50f;
    // Cámara: grados por píxel al mirar, metros por píxel al desplazar, m/s al volar y metros por paso de rueda.
    const float LookSpeed = 0.15f, PanSpeed = 0.05f, FlySpeed = 15f, DollyStep = 3f, FastFactor = 4f;

    SceneDoc _doc = new();
    // La escena de "Mis escenas" que se edita o se enseña, y si se edita (con panel) o solo se enseña.
    string _sceneId;
    bool _editing;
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
        _editing = SceneSwitcher.Editing;
        if (!_editing) return;
        BuildInterface();
        _gizmo = new SceneEditorGizmo(_canvas, ToCanvas);
        _supersampler = viewCamera.GetComponent<Supersampler>();
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLanguageChanged;
    }

    void Start()
    {
        PieceAnimator.Paused = false;
        if (!_editing)
        {
            // Solo enseñarla: las piezas se animan solas (PieceAnimator) y aquí no queda nada que hacer.
            _sceneId = SceneSwitcher.UserScene;
            _doc = LoadScene(_sceneId);
            Rebuild();
            ApplyCamera();
            enabled = false;
            return;
        }

        // La persona tapa justo lo que se está colocando: oculta mientras se edita.
        _personWasVisible = PersonCompositor.Visible;
        PersonCompositor.Visible = false;
        // Sin escena elegida (o ya borrada): la última que se guardó, o una nueva.
        string id = SceneSwitcher.UserScene;
        if (!MyScenes.Exists(id)) id = MyScenes.MostRecent?.id;
        if (id == null)
        {
            try
            {
                id = MyScenes.Create(null, new SceneDoc());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"SceneEditor: no se pudo crear la escena: {e.Message}");
            }
        }
        SwitchTo(id);
    }

    void OnDestroy()
    {
        if (!_editing) return;
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLanguageChanged;
        PersonCompositor.Visible = _personWasVisible;
        PieceAnimator.Paused = false;
        // Al salir por el menú (otra escena): sin miniatura, la cámara puede estar ya a medio deshacer.
        if (_dirty) SaveScene(thumbnail: false);
    }

    void OnApplicationQuit()
    {
        if (_editing && _dirty) SaveScene(thumbnail: false);
    }

    void OnLanguageChanged(Locale locale)
    {
        foreach (var (label, text) in _texts) label.text = text();
        foreach (var (label, width, size) in _shrunk) ShrinkToFit(label, width, size);
        RefreshCapacity();
        RefreshName();
        RebuildInspector();
    }

    // ---------- entrada ----------

    void Update()
    {
        TakeOpenedFile();
        if (_dirty && Time.unscaledTime >= _autosaveAt) SaveScene(thumbnail: true);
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
        ShowSharpPreview();
        UpdateSelectionFrame();
        var mouse = Mouse.current;
        Vector2? pointer = mouse != null && ScreenToCanvas(mouse.position.ReadValue()) is Vector2 p ? p : null;
        _gizmo.Update(_selected >= 0 && !ControlMenu.IsOpen ? _pieces[_selected] : null, viewCamera, pointer);
        RefreshToggles();
    }

    // La imagen de la ventana, al tamaño en píxeles con que se ve (Supersampler.DisplayAt), y no la de 1280×720 de la
    // cámara virtual estirada: en una ventana grande se veía borrosa.
    void ShowSharpPreview()
    {
        if (preview == null || _supersampler == null || !preview.TryGetComponent<UnityEngine.UI.RawImage>(out var image)) return;
        preview.GetWorldCorners(_corners); // Screen Space Overlay: el mundo son píxeles de la pantalla
        var size = _corners[2] - _corners[0];
        image.texture = _supersampler.DisplayAt(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y));
    }

    readonly Vector3[] _corners = new Vector3[4];
    Supersampler _supersampler;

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

        // La rueda solo mueve la cámara, haya o no una pieza elegida (el tamaño, con R).
        float scroll = mouse.scroll.ReadValue().y;
        if (!_dragging && !_gizmo.Dragging && !overUi && inView && Mathf.Abs(scroll) > 0.01f && !mouse.rightButton.isPressed)
        {
            bool shift = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
            Dolly(Mathf.Sign(scroll) * DollyStep * (shift ? FastFactor : 1f));
        }
    }

    void HandleKeys()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || ControlMenu.Typing) return;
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
        else if (!ctrl && keyboard.cKey.wasPressedThisFrame) ToggleCatalog();
        else if (!ctrl && keyboard.fKey.wasPressedThisFrame) Focus();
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
        if (mouse == null || _dragging || _gizmo.Dragging || ControlMenu.Typing) return;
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

    // F: la cámara se acerca a la pieza elegida hasta que llena buena parte de la imagen, sin girar (como en
    // Unity: la pieza queda en el centro). Sin pieza elegida no hace nada.
    void Focus()
    {
        if (_selected < 0) return;
        Bounds bounds = default;
        bool any = false;
        foreach (var renderer in _pieces[_selected].GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue; // como al elegir: ni partículas
            if (any) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            any = true;
        }
        if (!any) bounds = new Bounds(_pieces[_selected].position, Vector3.one);
        // La esfera que la envuelve, entera dentro del campo de visión vertical (en 16:9 es el más estrecho), con
        // un margen.
        float radius = Mathf.Max(bounds.extents.magnitude, 0.25f);
        float distance = radius * FocusMargin / Mathf.Sin(0.5f * _doc.camera.fov * Mathf.Deg2Rad);
        EditCamera(camera => camera.position = bounds.center - Quaternion.Euler(camera.rotation) * Vector3.forward * distance,
            "camera-focus");
    }

    const float FocusMargin = 1.3f;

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
        if (_doc.pieces.Count > SceneDoc.MaxPieces || !Fits())
        {
            _doc.pieces.RemoveAt(_doc.pieces.Count - 1);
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

    // ¿Cabe la escena en su tope? Si no, lo dice: el cambio que la llenó se deshace.
    bool Fits()
    {
        if (_doc.SizeBytes <= SceneDoc.MaxBytes) return true;
        ControlMenu.Toast(UiText.Get("editor.full"));
        return false;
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

    // Cada pieza va en un objeto propio con la posición, el giro y el tamaño del documento. Dentro, el que mueven
    // sus animaciones (PieceAnimator) y, dentro de ese, el prefab en su sitio: lo que se mueva solo (las islas
    // flotan) se mueve alrededor de ese punto.
    Transform Spawn(ScenePiece data)
    {
        var holder = new GameObject(data.piece).transform;
        holder.SetParent(_root, false);
        var motion = new GameObject("Motion").transform;
        motion.SetParent(holder, false);
        motion.gameObject.AddComponent<PieceAnimator>().Show(data);
        var definition = catalog != null ? catalog.Find(data.piece) : null;
        if (definition?.prefab != null)
        {
            var model = Instantiate(definition.prefab, motion, false).transform;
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
        if (_editing) RebuildInspector();
    }

    // ---------- la escena de "Mis escenas" ----------

    // La escena de ese id, sin las piezas que este catálogo no tiene. Vacía si no está o no se puede leer. Las de
    // "Comunidad" (bajadas del Workshop) se comprueban enteras otra vez desde el disco, firma incluida; si usan piezas
    // que esta versión no tiene, no se enseñan a medias: se avisa.
    SceneDoc LoadScene(string id)
    {
        if (CommunityScenes.IsCommunityId(id))
        {
            try
            {
                return CommunityScenes.LoadDoc(id, piece => catalog != null && catalog.Find(piece) != null).doc;
            }
            catch (MattePackage.LoadError e)
            {
                Debug.LogWarning($"SceneEditor: la escena de Comunidad '{id}' no se acepta: {e.Message}");
                ControlMenu.Toast(UiText.Get(e.UiKey));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"SceneEditor: no se pudo leer la escena de Comunidad '{id}': {e.Message}");
                ControlMenu.Toast(UiText.Get("editor.scene_load_failed"));
            }
            return new SceneDoc();
        }
        var doc = MyScenes.Load(id);
        if (doc == null)
        {
            if (MyScenes.Exists(id)) ControlMenu.Toast(UiText.Get("editor.scene_load_failed"));
            return new SceneDoc();
        }
        if (catalog != null) doc.pieces.RemoveAll(p => catalog.Find(p.piece) == null);
        return doc;
    }

    // Pasa a editar esa escena (al entrar, o con Nueva, Copiar o Importar). La de antes ya está guardada.
    void SwitchTo(string id)
    {
        _sceneId = id;
        SceneSwitcher.EditingScene(id);
        _doc = LoadScene(id);
        _undo.Clear();
        _redo.Clear();
        _dragging = false;
        _gizmo.EndDrag();
        _dirty = false;
        Rebuild();
        ApplyCamera();
        RefreshCapacity();
        RefreshName();
    }

    void SaveScene(bool thumbnail)
    {
        _dirty = false;
        if (!MyScenes.Exists(_sceneId)) return;
        try
        {
            byte[] png = null;
            if (thumbnail)
            {
                try
                {
                    png = Thumbnail();
                }
                catch (IOException e)
                {
                    Debug.LogWarning($"SceneEditor: sin miniatura: {e.Message}");
                }
            }
            MyScenes.Save(_sceneId, _doc, png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo guardar la escena: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.write_failed"));
        }
    }

    void Save()
    {
        SaveScene(thumbnail: true);
        ControlMenu.Toast(UiText.Get("editor.scene_saved"));
    }

    void Exit()
    {
        SaveScene(thumbnail: true);
        SceneSwitcher.ExitEditor();
    }

    void NewScene()
    {
        SaveScene(thumbnail: true);
        try
        {
            SwitchTo(MyScenes.Create(null, new SceneDoc()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo crear la escena: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.write_failed"));
        }
    }

    void CopyScene()
    {
        SaveScene(thumbnail: true);
        try
        {
            string copy = MyScenes.Duplicate(_sceneId, UiText.Get("editor.copy_suffix"));
            if (copy == null) return;
            SwitchTo(copy);
            ControlMenu.Toast(UiText.Get("editor.copied"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo copiar la escena: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.write_failed"));
        }
    }

    // Borrar pide un segundo clic en unos segundos ("¿Seguro?"); luego sale del editor.
    const float ConfirmSeconds = 3f;
    float _deleteArmedUntil = -1f;

    bool DeleteArmed => Time.unscaledTime < _deleteArmedUntil;

    void DeleteScene()
    {
        if (!DeleteArmed)
        {
            _deleteArmedUntil = Time.unscaledTime + ConfirmSeconds;
            return;
        }
        _deleteArmedUntil = -1f;
        try
        {
            MyScenes.Delete(_sceneId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo borrar la escena: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.write_failed"));
            return;
        }
        _dirty = false;
        SceneSwitcher.EditingScene(null);
        ControlMenu.Toast(UiText.Get("editor.deleted"));
        SceneSwitcher.ExitEditor();
    }

    void Rename(string title)
    {
        try
        {
            MyScenes.Rename(_sceneId, title);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo cambiar el nombre: {e.Message}");
        }
        RefreshName();
    }

    string Title => MyScenes.Find(_sceneId)?.title ?? UiText.Get("editor.default_name");
}
