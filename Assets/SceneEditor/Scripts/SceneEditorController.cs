using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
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
/// Los controles son los de la vista Scene de Unity (sus números salen de su código de referencia, SceneViewMotion):
/// Piezas
///   Clic                 elegir una (al soltar; clic en el vacío: ninguna)     Esc     no elegir ninguna
///   Q / W / E / R        mano (arrastrar mueve la vista), mover, girar, escalar (<see cref="SceneEditorGizmo"/>)
///   Z / X                controles en el centro o en el pivote; ejes locales o globales
///   Ctrl al arrastrar    en pasos (0,25 m, 15°, ×1)                  Mayús con W     mover en el plano de la pantalla
///   Supr                 borrarla                    Ctrl+D          duplicarla
/// Cámara (lo que se ve en la videollamada; se guarda con la escena). Gira y se acerca alrededor de un punto delante
/// de ella (el pivote, como en Unity); F lo pone en la pieza elegida.
///   Alt + izquierdo      orbitar alrededor del pivote
///   Botón central        desplazar (también Alt + central, Ctrl+Alt + izquierdo y la mano); Mayús: ×4
///   Rueda                acercar / alejar hacia el pivote             Alt + derecho   acercar / alejar arrastrando
///   Botón derecho        mirar; con él pulsado W A S D / Q E vuelan (aceleran; Mayús ×5) y la rueda cambia la velocidad
///   Flechas              volar adelante / atrás / a los lados
///   F                    encuadrar la pieza elegida (sin pieza, nada)
///   Barra                campo de visión y "Encuadre inicial"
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

    // Un clic con el izquierdo: elige al soltar si el ratón casi no se ha movido (como en Unity).
    bool _clicking;
    Vector2 _clickStart;
    const float ClickSlopPoints = 6f;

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
        _gizmo = new SceneEditorGizmo(_canvas, ToCanvas)
        {
            CurrentMode = s_tool, Pivot = s_pivot, Space = s_space, MinScale = MinScale, MaxScale = MaxScale,
        };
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

    // La herramienta y los ajustes del control, como en Unity se recuerdan al volver a entrar (mientras el programa
    // siga abierto). Sin limpieza automática de estáticos: se quieren conservar entre escenas.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static SceneEditorGizmo.Mode s_tool = SceneEditorGizmo.Mode.Move;
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static SceneEditorGizmo.PivotMode s_pivot = SceneEditorGizmo.PivotMode.Center;
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static SceneEditorGizmo.PivotRotation s_space = SceneEditorGizmo.PivotRotation.Local;

    void Update()
    {
        TakeOpenedFile();
        if (_dirty && Time.unscaledTime >= _autosaveAt) SaveScene(thumbnail: true);
        if (ControlMenu.IsOpen)
        {
            CancelPointer();
            return;
        }
        HandleCamera();
        HandleMouse();
        HandleKeys();
        UpdateFocus();
    }

    // El menú tapa el editor: se suelta lo que se estuviera arrastrando (lo ya movido se queda, con su deshacer).
    void CancelPointer()
    {
        FinishGizmoDrag();
        _clicking = false;
        _viewTool = ViewTool.None;
        _flyVelocity = Vector3.zero;
        _flySpeedTarget = 0f;
    }

    void LateUpdate()
    {
        ShowSharpPreview();
        UpdateSelectionFrame();
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        // Mientras se mueve la vista no se resalta ningún control (Handles.IsHovering).
        Vector2? pointer = mouse != null && _viewTool == ViewTool.None && !overUi &&
                           ScreenToCanvas(mouse.position.ReadValue()) is Vector2 p ? p : null;
        var target = _selected >= 0 && !ControlMenu.IsOpen ? _pieces[_selected] : null;
        _gizmo.Update(target, target != null ? PieceBounds(_selected).center : default, viewCamera, pointer,
            keyboard != null && keyboard.shiftKey.isPressed);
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

    // Puntos de pantalla de Unity (EditorGUIUtility.pixelsPerPoint): las velocidades de Unity van por punto.
    static float PixelsPerPoint => Screen.dpi > 0f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 4f) : 1f;

    void HandleMouse()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        var keyboard = Keyboard.current;
        bool alt = keyboard != null && keyboard.altKey.isPressed;
        bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        var screen = mouse.position.ReadValue();
        bool inView = ViewportPoint(screen, out var viewport);
        var ray = viewCamera.ViewportPointToRay(viewport);
        var canvasPoint = ScreenToCanvas(screen) ?? Vector2.zero;

        // Izquierdo: primero los controles de la pieza; si no hay ninguno bajo el ratón, un clic para elegir. Con
        // Alt (o con la mano) es de la vista (HandleCamera).
        if (mouse.leftButton.wasPressedThisFrame && _viewTool == ViewTool.None && !alt && !overUi && inView &&
            _gizmo.CurrentMode != SceneEditorGizmo.Mode.View)
        {
            if (_selected >= 0 && _gizmo.BeginDrag(_doc.pieces[_selected], ray, canvasPoint))
            {
                _gizmoBefore = _doc.ToJson();
                _gizmoMoved = false;
            }
            else
            {
                _clicking = true;
                _clickStart = screen;
            }
        }

        if (_gizmo.Dragging)
        {
            if (mouse.leftButton.isPressed)
            {
                var data = _doc.pieces[_selected];
                _gizmo.Drag(data, ray, canvasPoint, ctrl);
                data.Round();
                Apply(_selected);
                _gizmoMoved = true;
            }
            else FinishGizmoDrag();
        }

        if (_clicking)
        {
            // Arrastrar desde el vacío en Unity es el recuadro de selección; aquí, con una sola pieza, nada.
            if ((screen - _clickStart).magnitude > ClickSlopPoints * PixelsPerPoint) _clicking = false;
            else if (!mouse.leftButton.isPressed)
            {
                _clicking = false;
                if (ViewportPoint(_clickStart, out var clicked)) Select(Pick(clicked));
            }
        }

        // La rueda: con el botón derecho, la velocidad de vuelo; si no, acercar o alejar hacia el pivote.
        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f && !_gizmo.Dragging && !overUi && inView)
        {
            // Unity (Windows) da 3 por muesca, hacia abajo en positivo; el Input System, 1 o 120 hacia arriba.
            float notches = Mathf.Abs(scroll) >= 20f ? scroll / 120f : scroll;
            float delta = -notches * 3f;
            if (_viewTool == ViewTool.Fps) ChangeFlySpeed(delta);
            else ZoomWheel(delta);
        }
    }

    void FinishGizmoDrag()
    {
        if (!_gizmo.Dragging) return;
        _gizmo.EndDrag();
        if (!_gizmoMoved) return;
        Remember(_gizmoBefore);
        Changed();
    }

    void HandleKeys()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || ControlMenu.Typing) return;
        // Con el botón derecho pulsado las letras mueven la cámara (HandleCamera).
        if (_viewTool == ViewTool.Fps) return;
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
        else if (keyboard.escapeKey.wasPressedThisFrame)
        {
            // Como en Unity, Esc primero suelta la vista que se esté moviendo.
            if (_viewTool != ViewTool.None) _viewTool = ViewTool.None;
            else Select(-1);
        }
        else if (ctrl) return;
        else if (keyboard.qKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.View);
        else if (keyboard.wKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Move);
        else if (keyboard.eKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Rotate);
        else if (keyboard.rKey.wasPressedThisFrame) SetMode(SceneEditorGizmo.Mode.Scale);
        else if (keyboard.zKey.wasPressedThisFrame) TogglePivot();
        else if (keyboard.xKey.wasPressedThisFrame) ToggleSpace();
        else if (keyboard.cKey.wasPressedThisFrame) ToggleCatalog();
        else if (keyboard.fKey.wasPressedThisFrame) Focus();
    }

    void SetMode(SceneEditorGizmo.Mode mode)
    {
        if (_gizmo.Dragging) return;
        _gizmo.CurrentMode = s_tool = mode;
    }

    void TogglePivot()
    {
        if (_gizmo.Dragging) return;
        _gizmo.Pivot = s_pivot = s_pivot == SceneEditorGizmo.PivotMode.Center
            ? SceneEditorGizmo.PivotMode.Pivot
            : SceneEditorGizmo.PivotMode.Center;
    }

    void ToggleSpace()
    {
        if (_gizmo.Dragging) return;
        _gizmo.Space = s_space = s_space == SceneEditorGizmo.PivotRotation.Local
            ? SceneEditorGizmo.PivotRotation.Global
            : SceneEditorGizmo.PivotRotation.Local;
    }

    // ---------- cámara ----------

    // Como la vista Scene de Unity: la cámara mira a un pivote que tiene delante, a _pivotDistance. Orbitar gira
    // alrededor de él, la rueda acerca o aleja hacia él, desplazar lo lleva con la cámara y F lo pone en la pieza
    // elegida. No se guarda con la escena: al abrirla, a la distancia mediana de las piezas que se ven.
    float _pivotDistance = DefaultPivotDistance;
    const float DefaultPivotDistance = 10f, MinPivotDistance = 0.05f, MaxPivotDistance = 5000f;

    // Mientras se pulsa un botón: qué hace con la vista (Tools.s_LockedViewTool).
    enum ViewTool { None, Orbit, Pan, Zoom, Fps }
    ViewTool _viewTool;
    // El botón que lo empezó: al soltarlo, termina.
    ButtonControl _viewButton;
    float _zoomStart, _zoomSpeed, _zoomTotal;
    bool _zoomUseY;

    // Vuelo (SceneViewMotion.GetMovementDirection): 9 m/s que aceleran un 80 % por segundo mientras se mantiene la
    // tecla, por la velocidad de la cámara (0,01–2, la rueda con el botón derecho) y ×5 con Mayús; suavizado 0,4 s.
    const float FlySpeed = 9f, FlyAcceleration = 0.8f, FlyShiftModifier = 5f, FlyEasingSeconds = 0.4f;
    const float CameraSpeedMin = 0.01f, CameraSpeedMax = 2f;
    // La velocidad de la cámara, como la de Unity, dura mientras el programa siga abierto.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static float s_cameraSpeedNormalized = Mathf.InverseLerp(CameraSpeedMin, CameraSpeedMax, 1f);
    float _flySpeedTarget;
    Vector3 _flyVelocity;

    // Radianes por punto al mirar y al orbitar (0,003 en Unity).
    const float LookRadiansPerPoint = 0.003f;

    void HandleCamera()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        if (mouse == null || ControlMenu.Typing) return;
        bool alt = keyboard != null && keyboard.altKey.isPressed;
        bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
        bool shift = keyboard != null && keyboard.shiftKey.isPressed;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool inView = ViewportPoint(mouse.position.ReadValue(), out _);

        // Empezar: solo si se pulsa sobre la escena y no se arrastra ya un control (GUIUtility.hotControl == 0).
        if (_viewTool == ViewTool.None && !_gizmo.Dragging && !_clicking && !overUi && inView)
        {
            if (mouse.rightButton.wasPressedThisFrame) Begin(alt ? ViewTool.Zoom : ViewTool.Fps, mouse.rightButton);
            else if (mouse.middleButton.wasPressedThisFrame) Begin(ViewTool.Pan, mouse.middleButton);
            else if (mouse.leftButton.wasPressedThisFrame)
            {
                if (alt && ctrl) Begin(ViewTool.Pan, mouse.leftButton);
                else if (alt) Begin(ViewTool.Orbit, mouse.leftButton);
                else if (_gizmo.CurrentMode == SceneEditorGizmo.Mode.View) Begin(ViewTool.Pan, mouse.leftButton);
            }
        }
        if (_viewTool != ViewTool.None && (_viewButton == null || !_viewButton.isPressed)) _viewTool = ViewTool.None;

        var delta = mouse.delta.ReadValue() / PixelsPerPoint; // en puntos, hacia arriba en positivo
        if (_viewTool != ViewTool.None) _focusing = false;
        switch (_viewTool)
        {
            case ViewTool.Orbit:
                if (delta.sqrMagnitude > 0f) Orbit(delta);
                break;
            case ViewTool.Pan:
                if (delta.sqrMagnitude > 0f) Pan(delta * PixelsPerPoint, shift);
                break;
            case ViewTool.Zoom:
                if (delta.sqrMagnitude > 0f) ZoomDrag(delta, shift);
                break;
            case ViewTool.Fps:
                if (delta.sqrMagnitude > 0f) Look(delta);
                break;
        }

        // Volar: W A S D / Q E con el botón derecho; las flechas, con el ratón sobre la escena.
        var motion = Vector3.zero;
        if (keyboard != null && !_gizmo.Dragging)
        {
            if (_viewTool == ViewTool.Fps)
            {
                if (keyboard.wKey.isPressed) motion += Vector3.forward;
                if (keyboard.sKey.isPressed) motion += Vector3.back;
                if (keyboard.dKey.isPressed) motion += Vector3.right;
                if (keyboard.aKey.isPressed) motion += Vector3.left;
                if (keyboard.eKey.isPressed) motion += Vector3.up;
                if (keyboard.qKey.isPressed) motion += Vector3.down;
            }
            if (inView && !overUi && !ctrl && !alt)
            {
                if (keyboard.upArrowKey.isPressed) motion += Vector3.forward;
                if (keyboard.downArrowKey.isPressed) motion += Vector3.back;
                if (keyboard.rightArrowKey.isPressed) motion += Vector3.right;
                if (keyboard.leftArrowKey.isPressed) motion += Vector3.left;
            }
        }
        Fly(motion, shift);
    }

    void Begin(ViewTool tool, ButtonControl button)
    {
        _viewTool = tool;
        _viewButton = button;
        _zoomStart = _pivotDistance;
        _zoomSpeed = Mathf.Max(Mathf.Abs(_zoomStart), .3f);
        _zoomTotal = 0f;
    }

    Vector3 Pivot => _eye.position + Quaternion.Euler(_eye.rotation) * Vector3.forward * _pivotDistance;

    // Mirar (botón derecho): gira la cámara sobre sí misma; el pivote va delante. Sin dar la vuelta arriba ni abajo.
    void Look(Vector2 delta) => EditCamera(camera => camera.rotation = Turned(camera.rotation, delta));

    // Orbitar (Alt + izquierdo): el mismo giro, pero alrededor del pivote.
    void Orbit(Vector2 delta)
    {
        var pivot = Pivot;
        EditCamera(camera =>
        {
            camera.rotation = Turned(camera.rotation, delta);
            camera.position = pivot - Quaternion.Euler(camera.rotation) * Vector3.forward * _pivotDistance;
        });
    }

    static Vector3 Turned(Vector3 rotation, Vector2 delta)
    {
        float degrees = LookRadiansPerPoint * Mathf.Rad2Deg;
        float pitch = Mathf.Clamp(SignedAngle(rotation.x) - delta.y * degrees, -89f, 89f);
        return new Vector3(pitch, rotation.y + delta.x * degrees, 0f);
    }

    // Desplazar: el punto del pivote se queda bajo el ratón (SceneViewMotion.ScreenToWorldDistance). Mayús: ×4.
    void Pan(Vector2 pixels, bool fast)
    {
        if (preview == null) return;
        preview.GetWorldCorners(_corners);
        float height = Mathf.Max(1f, _corners[1].y - _corners[0].y);
        float metresPerPixel = 2f * _pivotDistance * Mathf.Tan(0.5f * _eye.fov * Mathf.Deg2Rad) / height;
        var move = -(pixels * metresPerPixel) * (fast ? 4f : 1f);
        EditCamera(camera =>
        {
            var rotation = Quaternion.Euler(camera.rotation);
            camera.position += rotation * new Vector3(move.x, move.y, 0f);
        });
    }

    // La rueda (SceneViewMotion.HandleScrollWheel): la distancia al pivote cambia un 1,5 % por cada unidad de Unity
    // (4,5 % por muesca), hacia el centro de la imagen.
    void ZoomWheel(float delta)
    {
        float relative = Mathf.Abs(_pivotDistance) * delta * .015f;
        const float minDelta = .0001f;
        if (relative > 0f && relative < minDelta) relative = minDelta;
        else if (relative < 0f && relative > -minDelta) relative = -minDelta;
        SetPivotDistance(_pivotDistance + relative, "camera-zoom");
    }

    // Alt + derecho (SceneViewMotion, ViewTool.Zoom): derecha o abajo acerca, izquierda o arriba aleja.
    void ZoomDrag(Vector2 delta, bool shift)
    {
        // HandleUtility.niceMouseDeltaZoom con Alt pulsado (aceleración ×0,25, ×4 con Mayús). En Unity el ratón va
        // hacia abajo en positivo.
        var d = new Vector2(-delta.x, delta.y);
        float largest = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
        if (largest > 0f && Mathf.Abs(Mathf.Abs(d.x) - Mathf.Abs(d.y)) / largest > .1f) _zoomUseY = Mathf.Abs(d.y) >= Mathf.Abs(d.x);
        float acceleration = (shift ? 4f : 1f) * .25f;
        float nice = (_zoomUseY ? Mathf.Sign(d.y) : Mathf.Sign(d.x)) * d.magnitude * acceleration;
        float zoomDelta = nice * (shift ? 9f : 3f);
        _zoomTotal += zoomDelta;
        float distance = _zoomTotal < 0f
            ? _zoomStart * (1f + _zoomTotal * .001f)
            : _pivotDistance + zoomDelta * _zoomSpeed * .003f;
        SetPivotDistance(distance, "camera-zoom");
    }

    // Acerca o aleja la cámara hasta esa distancia del pivote, sin moverlo.
    void SetPivotDistance(float distance, string gesture)
    {
        _focusing = false;
        var pivot = Pivot;
        _pivotDistance = Mathf.Clamp(distance, MinPivotDistance, MaxPivotDistance);
        EditCamera(camera => camera.position = pivot - Quaternion.Euler(camera.rotation) * Vector3.forward * _pivotDistance,
            gesture);
    }

    void ChangeFlySpeed(float delta)
    {
        s_cameraSpeedNormalized = Mathf.Clamp01(s_cameraSpeedNormalized - delta * .01f);
        float speed = CameraSpeed;
        ControlMenu.Toast(speed.ToString(speed < 0.1f ? "0.###" : speed < 10f ? "0.00" : "0") + "x");
    }

    static float CameraSpeed => Mathf.Lerp(CameraSpeedMin, CameraSpeedMax, s_cameraSpeedNormalized);

    void Fly(Vector3 motion, bool fast)
    {
        float dt = Time.unscaledDeltaTime;
        if (motion.sqrMagnitude > 0f)
        {
            _focusing = false;
            _flySpeedTarget = _flySpeedTarget < Mathf.Epsilon ? FlySpeed : _flySpeedTarget * Mathf.Pow(FlyAcceleration + 1f, dt);
        }
        else _flySpeedTarget = 0f;
        var target = motion.normalized * (_flySpeedTarget * CameraSpeed * (fast ? FlyShiftModifier : 1f));
        // El suavizado de Unity (AnimVector3 con 0,4 s), como un acercamiento exponencial.
        _flyVelocity = Vector3.Lerp(_flyVelocity, target, 1f - Mathf.Exp(-dt * 4f / FlyEasingSeconds));
        if (target.sqrMagnitude == 0f && _flyVelocity.sqrMagnitude < 1e-4f)
        {
            _flyVelocity = Vector3.zero;
            return;
        }
        var step = _flyVelocity * dt;
        EditCamera(camera => camera.position += Quaternion.Euler(camera.rotation) * step);
    }

    // F (SceneView.FrameSelected): el pivote al centro de la pieza y la distancia que deja ver entera la esfera que
    // la envuelve, sin girar; en medio segundo. Sin pieza elegida no hace nada.
    void Focus()
    {
        if (_selected < 0) return;
        var bounds = PieceBounds(_selected);
        float radius = bounds.extents.magnitude;
        if (radius < Mathf.Epsilon) radius = 10f;
        _focusFromPivot = Pivot;
        _focusFromDistance = _pivotDistance;
        _focusToPivot = bounds.center;
        _focusToDistance = Mathf.Clamp(radius / Mathf.Sin(0.5f * _eye.fov * Mathf.Deg2Rad), MinPivotDistance, MaxPivotDistance);
        _focusStart = Time.unscaledTime;
        _focusing = true;
    }

    const float FocusSeconds = 0.5f;
    bool _focusing;
    float _focusStart, _focusFromDistance, _focusToDistance;
    Vector3 _focusFromPivot, _focusToPivot;

    void UpdateFocus()
    {
        if (!_focusing) return;
        float t = Mathf.Clamp01((Time.unscaledTime - _focusStart) / FocusSeconds);
        float eased = 1f - Mathf.Pow(1f - t, 3f);
        var pivot = Vector3.Lerp(_focusFromPivot, _focusToPivot, eased);
        _pivotDistance = Mathf.Lerp(_focusFromDistance, _focusToDistance, eased);
        EditCamera(camera => camera.position = pivot - Quaternion.Euler(camera.rotation) * Vector3.forward * _pivotDistance,
            "camera-focus");
        if (t >= 1f) _focusing = false;
    }

    // Lo que ocupan las mallas de la pieza (sin partículas); si no tiene, un metro alrededor de su origen.
    Bounds PieceBounds(int index)
    {
        Bounds bounds = default;
        bool any = false;
        foreach (var renderer in _pieces[index].GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue; // como al elegir: ni partículas
            if (any) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            any = true;
        }
        return any ? bounds : new Bounds(_pieces[index].position, Vector3.one);
    }

    // Al abrir una escena: el pivote a la distancia mediana de las piezas que hay delante (sin ninguna, 10 m). La
    // mediana, para que una pieza muy lejos (el sol, el cielo) no lo lleve al fondo.
    void ResetPivot()
    {
        _focusing = false;
        var eye = Quaternion.Euler(_eye.rotation) * Vector3.forward;
        var depths = new List<float>();
        foreach (var piece in _doc.pieces)
        {
            float depth = Vector3.Dot(piece.position - _eye.position, eye);
            if (depth > 0.1f) depths.Add(depth);
        }
        depths.Sort();
        _pivotDistance = depths.Count > 0 ? Mathf.Clamp(depths[depths.Count / 2], 1f, MaxPivotDistance) : DefaultPivotDistance;
    }

    void SetFov(float fov)
    {
        if (Mathf.Abs(fov - _doc.camera.fov) < 0.05f) return;
        EditCamera(camera => camera.fov = fov);
    }

    void ResetCamera()
    {
        EditCamera(camera =>
        {
            camera.position = Vector3.zero;
            camera.rotation = Vector3.zero;
            camera.fov = SceneCamera.DefaultFov;
        }, "camera-reset");
        ResetPivot();
    }

    void EditCamera(Action<SceneCamera> change, string gesture = "camera")
    {
        if (gesture != _gesture || Time.unscaledTime - _gestureAt > GestureMergeSeconds) Remember(_doc.ToJson());
        _gesture = gesture;
        _gestureAt = Time.unscaledTime;
        change(_eye);
        _eye.fov = Mathf.Clamp(_eye.fov, SceneCamera.MinFov, SceneCamera.MaxFov);
        _doc.camera = _eye.Clone();
        _doc.camera.Round();
        ShowCamera();
        Changed();
    }

    // La cámara tal cual se mueve. En el documento va redondeada (1 cm, 0,1°): si se redondeara a cada paso, los
    // pasos pequeños (volar despacio, la rueda muy cerca) se perderían.
    SceneCamera _eye = new();

    // La cámara del documento (al abrir la escena, al deshacer).
    void ApplyCamera()
    {
        _eye = _doc.camera.Clone();
        ShowCamera();
    }

    void ShowCamera()
    {
        viewCamera.transform.SetPositionAndRotation(_eye.position, Quaternion.Euler(_eye.rotation));
        viewCamera.fieldOfView = _eye.fov;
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
        _clicking = false;
        _gizmo.EndDrag();
        _focusing = false;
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
        _clicking = false;
        _gizmo.EndDrag();
        _dirty = false;
        Rebuild();
        ApplyCamera();
        ResetPivot();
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
