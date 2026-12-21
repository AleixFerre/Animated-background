using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Los controles en pantalla de la pieza elegida en el editor de escenas (<see cref="SceneEditorController"/>), hechos
/// como los de la vista Scene de Unity (portados de su código de referencia: PositionHandle, RotationHandle, Disc,
/// FreeRotate, ScaleHandle y SliderScale), con sus colores, medidas y reglas:
///   Mover (W)    tres flechas (rojo x, verde y, azul z) y tres cuadrados de plano, puestos hacia la cámara. Con
///                Mayús, en vez de los planos, un cuadrado en el centro que mueve en el plano de la pantalla.
///   Girar (E)    un aro por eje (solo la mitad que mira a la cámara), un aro gris más grande para girar en el plano
///                de la pantalla y, dentro, la bola para girar libre. Al girar, el ángulo se ve como un quesito.
///   Escalar (R)  las piezas tienen un solo tamaño: es la escala con "proporciones fijas" de Unity, en gris; cualquier
///                eje o el cubo del centro escala la pieza entera.
/// Ctrl al arrastrar: en pasos (0,25 m, 15° y ×1, los de Unity). Un eje casi de frente a la cámara se desvanece y no
/// se puede coger. El tamaño en pantalla es fijo (80 puntos, HandleUtility.GetHandleSize).
/// Pivote / Centro (Z): los controles en el origen de la pieza o en el centro de sus mallas (gira y escala a su
/// alrededor). Local / Global (X): los ejes de la pieza o los del mundo.
/// Se dibujan en el lienzo del editor (solo en la ventana, nunca en la videollamada) proyectando sus puntos 3D con la
/// cámara de la escena, y se eligen por cercanía en pantalla, como en Unity.
/// </summary>
public sealed class SceneEditorGizmo
{
    public enum Mode { View, Move, Rotate, Scale }
    public enum PivotMode { Center, Pivot }
    public enum PivotRotation { Local, Global }
    public enum Handle { None, X, Y, Z, XY, YZ, XZ, Center, CameraAxis }

    // Colores de Unity (Handles.xAxisColor, …).
    static readonly Color[] AxisColors =
    {
        new(219f / 255f, 62f / 255f, 29f / 255f, .93f),
        new(154f / 255f, 243f / 255f, 72f / 255f, .93f),
        new(58f / 255f, 122f / 255f, 248f / 255f, .93f),
    };
    static readonly Color CenterColor = new(.8f, .8f, .8f, .93f);
    static readonly Color SelectedColor = new(246f / 255f, 242f / 255f, 50f / 255f, .89f);
    static readonly Color DisabledColor = new(.5f, .5f, .5f, .5f);
    static readonly Color ProportionalColor = new(190f / 255f, 190f / 255f, 190f / 255f, 1f);
    static readonly Color FreeRotateColor = new(0f, 0f, 0f, .3f);
    static readonly Color DimmingColor = new(0f, 0f, 0f, .078f);
    static readonly Color HoverIntensity = new(1f, 1f, 1f, 1.33f);

    // Medidas de Unity, en puntos de pantalla o en partes del tamaño del control.
    const float HandleSizePoints = 80f, LineThickness = 2f, HoverExtraThickness = 1f, HoverExtraScale = 1.05f;
    const float PickDistance = 5f, RingGrabZoneScale = 0.3f, CameraViewThreshold = 0.6f;
    const float PlaneSize = 0.25f, FreeMoveSize = 0.15f, CameraRingSize = 1.1f;
    static readonly float LerpStart1 = Mathf.Cos(25f * Mathf.Deg2Rad), LerpEnd1 = Mathf.Cos(15f * Mathf.Deg2Rad);
    static readonly float LerpStart2 = Mathf.Cos(170f * Mathf.Deg2Rad), LerpEnd2 = Mathf.Cos(175f * Mathf.Deg2Rad);

    /// <summary>Pasos con Ctrl (EditorSnapSettings por defecto): metros, grados y veces el tamaño.</summary>
    public const float MoveSnap = 0.25f, RotateSnap = 15f, ScaleSnap = 1f;

    const int DiscSegments = 64, ConeSegments = 16;

    public Mode CurrentMode = Mode.Move;
    public PivotMode Pivot = PivotMode.Center;
    public PivotRotation Space = PivotRotation.Local;
    public float MinScale = 0.05f, MaxScale = 50f;

    public Handle Hovered { get; private set; }
    public bool Dragging => _active != Handle.None;

    readonly GizmoLines _lines;
    readonly Func<Vector3, Vector2?> _toCanvas;

    // El fotograma: cámara, sitio, giro y tamaño del control, puntos de pantalla en unidades del lienzo.
    Camera _camera;
    Vector3 _pos;
    Quaternion _rot = Quaternion.identity;
    float _size, _px = 1f;
    Vector3 _viewLocal;
    readonly float[] _lerp = new float[3];
    bool _shift, _layout;
    Vector2? _mouse;
    float _nearest;
    Handle _nearestHandle;

    // El arrastre.
    Handle _active = Handle.None;
    Vector3 _startPosition, _startHandlePos, _moveDelta;
    Quaternion _startRotation, _startHandleRot, _dragHandleRot, _freeRotation;
    float _startScale, _scaleFactor = 1f, _rotationDist, _axisParam;
    Vector2 _startMouse, _lastMouse;
    Vector3 _axisDir, _planeA, _planeB, _planeNormal, _startHit, _ringAxis, _ringStart;
    bool _freeMode;
    Vector3 _planeOctant = Vector3.one;

    readonly List<Vector2> _poly = new();
    readonly List<Vector3> _world = new();

    /// <param name="parent">El lienzo del editor.</param>
    /// <param name="toCanvas">De un punto del mundo a su sitio en el lienzo (null si queda detrás de la cámara).</param>
    public SceneEditorGizmo(RectTransform parent, Func<Vector3, Vector2?> toCanvas)
    {
        var rect = new GameObject("Controles", typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.zero;
        _lines = rect.gameObject.AddComponent<GizmoLines>();
        _lines.raycastTarget = false;
        _toCanvas = toCanvas;
    }

    /// <summary>
    /// Redibuja los controles de esa pieza (null: ninguna) y mira cuál toca el ratón.
    /// </summary>
    /// <param name="center">El centro de sus mallas (para <see cref="PivotMode.Center"/>).</param>
    /// <param name="shift">Mayús pulsada: mover en el plano de la pantalla.</param>
    public void Update(Transform target, Vector3 center, Camera camera, Vector2? mouse, bool shift)
    {
        _camera = camera;
        _mouse = mouse;
        _lines.Clear();
        bool show = target != null && CurrentMode != Mode.View;
        if (show) show = Prepare(target, center, shift);
        if (!show)
        {
            Hovered = Handle.None;
            if (_active != Handle.None && target == null) _active = Handle.None;
            _lines.SetVerticesDirty();
            return;
        }

        // Como en Unity: una pasada para ver qué control está más cerca del ratón y otra para pintar.
        _layout = true;
        _nearest = PickDistance * _px;
        _nearestHandle = Handle.None;
        if (_active == Handle.None && mouse.HasValue) Do();
        Hovered = _active != Handle.None ? _active : _nearestHandle;
        _layout = false;
        Do();
        _lines.SetVerticesDirty();
    }

    // Sitio, giro y tamaño del control; false si no se ve (detrás de la cámara).
    bool Prepare(Transform target, Vector3 center, bool shift)
    {
        var canvas = _lines.canvas;
        float pixelsPerPoint = Screen.dpi > 0f ? Mathf.Clamp(Screen.dpi / 96f, 1f, 4f) : 1f;
        _px = pixelsPerPoint / (canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f);

        if (_active == Handle.None)
        {
            _pos = Pivot == PivotMode.Center ? center : target.position;
            _rot = Space == PivotRotation.Local ? target.rotation : Quaternion.identity;
            _shift = shift;
        }
        else if (CurrentMode == Mode.Move)
        {
            _pos = _startHandlePos + _moveDelta;
            _rot = _startHandleRot;
        }
        else
        {
            // Girando o escalando, el control se queda donde empezó (Tools.LockHandlePosition).
            _pos = _startHandlePos;
            _rot = CurrentMode == Mode.Rotate ? _dragHandleRot : _startHandleRot;
        }

        // HandleUtility.GetHandleSize: lo que mide en el mundo, a esa distancia, un trozo de 80 puntos de pantalla.
        var eye = _camera.transform;
        float depth = Vector3.Dot(_pos - eye.position, eye.forward);
        if (depth <= _camera.nearClipPlane) return false;
        var a = _toCanvas(eye.position + eye.forward * depth);
        var b = _toCanvas(eye.position + eye.forward * depth + eye.right);
        if (!a.HasValue || !b.HasValue) return false;
        float unitsPerMetre = Vector2.Distance(a.Value, b.Value);
        if (unitsPerMetre < 1e-6f) return false;
        _size = HandleSizePoints * _px / unitsPerMetre;

        // Lo que se desvanece cada eje según lo de frente que esté a la cámara (Handles.GetCameraViewLerpForWorldAxis).
        _viewLocal = Quaternion.Inverse(_rot) * (_pos - eye.position).normalized;
        for (int i = 0; i < 3; i++)
        {
            float dot = _viewLocal[i];
            _lerp[i] = Mathf.Max(Mathf.InverseLerp(LerpStart1, LerpEnd1, dot), Mathf.InverseLerp(LerpStart2, LerpEnd2, dot));
        }
        return true;
    }

    void Do()
    {
        switch (CurrentMode)
        {
            case Mode.Move: DoMove(); break;
            case Mode.Rotate: DoRotate(); break;
            case Mode.Scale: DoScale(); break;
        }
    }

    static Vector3 AxisVector(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
    static Handle AxisHandle(int i) => i == 0 ? Handle.X : i == 1 ? Handle.Y : Handle.Z;
    // Planos como en Unity: 0 = XY (normal z), 1 = YZ (normal x), 2 = XZ (normal y).
    static Handle PlaneHandle(int i) => i == 0 ? Handle.XY : i == 1 ? Handle.YZ : Handle.XZ;

    static bool PlaneHasAxis(Handle plane, int axis) => plane switch
    {
        Handle.XY => axis is 0 or 1,
        Handle.YZ => axis is 1 or 2,
        Handle.XZ => axis is 0 or 2,
        _ => false,
    };

    static int PlaneIndex(Handle plane) => plane == Handle.XY ? 0 : plane == Handle.YZ ? 1 : 2;

    // Los ejes de más lejos a más cerca (Handles.CalcDrawOrder), para que los de delante tapen a los de detrás.
    readonly int[] _order = new int[3];

    int[] DrawOrder()
    {
        var v = _viewLocal;
        _order[0] = 0;
        _order[1] = 1;
        _order[2] = 2;
        if (v.y > v.x) Swap(ref v, 1, 0);
        if (v.z > v.y) Swap(ref v, 2, 1);
        if (v.y > v.x) Swap(ref v, 1, 0);
        return _order;
    }

    void Swap(ref Vector3 v, int a, int b)
    {
        (v[a], v[b]) = (v[b], v[a]);
        (_order[a], _order[b]) = (_order[b], _order[a]);
    }

    // ---------- colores ----------

    bool IsHot(Handle handle) => _active == handle;
    bool IsHovering(Handle handle) => _active == Handle.None && Hovered == handle;

    // Handles.SetupHandleColor: el que se arrastra en amarillo; bajo el ratón, más vivo y más grueso.
    Color Setup(Handle handle, Color color, out float thickness)
    {
        thickness = LineThickness;
        if (IsHot(handle)) return SelectedColor;
        if (!IsHovering(handle)) return color;
        thickness += HoverExtraThickness;
        var hover = color * HoverIntensity;
        return new Color(Mathf.Clamp01(hover.r), Mathf.Clamp01(hover.g), Mathf.Clamp01(hover.b), Mathf.Clamp01(hover.a));
    }

    // Handles.GetFadedAxisColor: nunca se desvanece el que está bajo el ratón o se arrastra.
    Color Faded(Color color, float fade, Handle handle) =>
        IsHot(handle) || Hovered == handle ? color : Color.Lerp(color, Color.clear, fade);

    // ---------- mover ----------

    void DoMove()
    {
        bool hot = _active != Handle.None;
        if (!hot) _freeMode = _shift;
        bool free = _freeMode;

        // Los cuadrados de plano, en el octante que mira a la cámara (no cambian mientras se arrastra).
        if (!free)
        {
            for (int i = 0; i < 3; i++)
            {
                var handle = PlaneHandle(i);
                if (hot && _active != handle) continue;
                float lerp = hot ? 0f : Mathf.Max(_lerp[i], _lerp[(i + 1) % 3]);
                if (lerp > CameraViewThreshold) continue;
                DoPlane(i, handle, lerp);
            }
        }

        foreach (int i in DrawOrder())
        {
            var handle = AxisHandle(i);
            bool thisHot = _active == handle;
            float lerp = thisHot ? 0f : _lerp[i];
            if (lerp > CameraViewThreshold) continue;
            var color = Faded(AxisColors[i], lerp, handle);
            if (hot && !thisHot) color = DisabledColor;
            if (hot && PlaneHasAxis(_active, i)) color = SelectedColor;
            var dir = _rot * AxisVector(i);

            // Handles.ArrowHandleCap: raya hasta 0,9 y cono de 0,2 centrado en la punta.
            var lineEnd = _pos + dir * (_size * 0.9f);
            var conePos = _pos + dir * _size;
            float coneSize = _size * 0.2f;
            if (_layout)
            {
                AddControl(handle, Mathf.Min(DistanceToLine(_pos, lineEnd), DistanceToCone(conePos, dir, coneSize)));
                continue;
            }
            color = Setup(handle, color, out float thickness);
            if (IsHovering(handle)) coneSize *= HoverExtraScale;
            bool facingAway = Vector3.Dot(_camera.transform.forward, dir) < 0f;
            if (facingAway)
            {
                Line(_pos, lineEnd, color, thickness);
                Cone(conePos, dir, coneSize, color);
            }
            else
            {
                Cone(conePos, dir, coneSize, color);
                Line(_pos, lineEnd, color, thickness);
            }
        }

        // Con Mayús: el cuadrado del centro, para mover en el plano de la pantalla.
        if (free && (_active == Handle.Center || !hot))
        {
            float half = _size * FreeMoveSize;
            var eye = _camera.transform;
            Rectangle(_pos, eye.right * half, eye.up * half, out var corners);
            if (_layout)
            {
                AddControl(Handle.Center, DistanceToPolygon(corners));
                return;
            }
            var color = Setup(Handle.Center, CenterColor, out _);
            Outline(corners, color, 1f);
        }
    }

    void DoPlane(int i, Handle handle, float lerp)
    {
        int axis1 = i, axis2 = (i + 1) % 3, normal = (i + 2) % 3;
        if (_active == Handle.None)
        {
            _planeOctant[axis1] = _viewLocal[axis1] > 0.01f ? -1f : 1f;
            _planeOctant[axis2] = _viewLocal[axis2] > 0.01f ? -1f : 1f;
        }
        float side = _size * PlaneSize;
        var a = _rot * AxisVector(axis1);
        var b = _rot * AxisVector(axis2);
        var center = _pos + (a * _planeOctant[axis1] + b * _planeOctant[axis2]) * (side * 0.5f);
        Rectangle(center, a * (side * 0.5f), b * (side * 0.5f), out var corners);
        if (_layout)
        {
            AddControl(handle, DistanceToPolygon(corners));
            return;
        }
        var color = Faded(AxisColors[normal], lerp, handle);
        float faceOpacity = 0.1f;
        if (IsHot(handle))
        {
            color = SelectedColor;
            faceOpacity = 0.8f;
        }
        else if (IsHovering(handle)) faceOpacity = 0.4f;
        Fill(corners, new Color(color.r, color.g, color.b, color.a * faceOpacity));
        Outline(corners, Setup(handle, color, out _), 1f);
    }

    // ---------- girar ----------

    void DoRotate()
    {
        bool hot = _active != Handle.None;
        var eye = _camera.transform;

        // La bola: girar libre arrastrando por dentro (UnityEditorInternal.FreeRotate).
        if (_active == Handle.Center || !hot)
        {
            if (_layout) AddControl(Handle.Center, DistanceToCircle(_pos, _size) + PickDistance * _px);
            else
            {
                var color = Setup(Handle.Center, FreeRotateColor, out float thickness);
                WireDisc(_pos, eye.forward, _size, color, thickness);
                if (IsHovering(Handle.Center) || IsHot(Handle.Center)) SolidDisc(_pos, eye.forward, _size, DimmingColor);
            }
        }

        for (int i = 0; i < 3; i++)
            DoDisc(AxisHandle(i), _rot * AxisVector(i), _size, true, AxisColors[i]);

        if (hot && !_layout) WireDisc(_pos, eye.forward, _size, DisabledColor, LineThickness);

        // El aro de fuera: girar en el plano de la pantalla.
        if (_active == Handle.CameraAxis || !hot)
        {
            var axis = _active == Handle.CameraAxis ? _ringAxis : eye.forward;
            DoDisc(Handle.CameraAxis, axis, _size * CameraRingSize, false, CenterColor);
        }
    }

    // UnityEditorInternal.Disc: un aro (o su mitad de delante) que se coge cerca de la raya.
    void DoDisc(Handle handle, Vector3 axis, float radius, bool cutoffPlane, Color color)
    {
        var cam = _camera.transform.forward;
        if (Mathf.Abs(Vector3.Dot(cam, axis)) > .999f) cutoffPlane = false;
        var from = Vector3.Cross(axis, cam).normalized;
        if (_layout)
        {
            float distance = cutoffPlane ? DistanceToArc(_pos, axis, from, 180f, radius) : DistanceToArc(_pos, axis, AnyPerpendicular(axis), 360f, radius);
            AddControl(handle, distance * RingGrabZoneScale);
            return;
        }
        color = Setup(handle, color, out float thickness);
        if (IsHot(handle))
        {
            // El ángulo girado: dos radios y el quesito, y con Ctrl las marcas de cada paso.
            var start = (_ringStart - _pos).normalized;
            Line(_pos, _pos + start * radius, SelectedColor, 1f);
            float d = -Mathf.Sign(_rotationDist) * Mathf.Repeat(Mathf.Abs(_rotationDist), 360f);
            var end = Quaternion.AngleAxis(d, axis) * start;
            Line(_pos, _pos + end * radius, SelectedColor, 1f);
            var pie = SelectedColor * new Color(1f, 1f, 1f, .2f);
            for (int i = 0, turns = (int)Mathf.Abs(_rotationDist / 360f); i < turns; i++) SolidDisc(_pos, axis, radius, pie);
            SolidArc(_pos, axis, start, d, radius, pie);
            if (_snapping)
            {
                SnapMarkers(axis, radius, 0.1f, RotateSnap, start);
                SnapMarkers(axis, radius, 0.2f, 45f, start);
            }
        }
        if (IsHot(handle) || !cutoffPlane) WireDisc(_pos, axis, radius, color, thickness);
        else Arc(_pos, axis, from, 180f, radius, color, thickness);
    }

    void SnapMarkers(Vector3 axis, float radius, float markerSize, float step, Vector3 from)
    {
        int iterations = Mathf.Min(Mathf.FloorToInt(360f / step), 360 / 5);
        int count = Mathf.RoundToInt(iterations * 0.5f);
        for (int i = -count; i < count; i++)
        {
            var u = Quaternion.AngleAxis(i * step, axis) * from;
            Line(_pos + (1f - markerSize) * radius * u, _pos + radius * u, SelectedColor, 1f);
        }
    }

    bool _snapping;

    // ---------- escalar ----------

    void DoScale()
    {
        bool hot = _active != Handle.None;
        bool centerHot = _active == Handle.Center;
        float length = _size * (hot ? _scaleFactor : 1f);
        foreach (int i in DrawOrder())
        {
            var handle = AxisHandle(i);
            float lerp = hot ? 0f : _lerp[i];
            if (lerp > CameraViewThreshold) continue;
            var color = Faded(ProportionalColor, lerp, handle);
            if (hot) color = SelectedColor; // proporciones fijas: al arrastrar uno, todos en amarillo
            var dir = _rot * AxisVector(i);
            float capSize = _size * 0.1f;
            var cubePos = _pos + dir * length;
            if (_layout)
            {
                AddControl(handle, Mathf.Min(DistanceToLine(_pos, cubePos), DistanceToCube(cubePos, _rot, capSize)));
                continue;
            }
            color = Setup(handle, color, out float thickness);
            if (IsHovering(handle)) capSize *= HoverExtraScale;
            var lineEnd = _pos + dir * (length - capSize * 0.5f);
            bool facingAway = Vector3.Dot(_camera.transform.forward, dir) < 0f;
            if (facingAway)
            {
                Line(_pos, lineEnd, color, thickness);
                Cube(cubePos, _rot, capSize, color);
            }
            else
            {
                Cube(cubePos, _rot, capSize, color);
                Line(_pos, lineEnd, color, thickness);
            }
        }

        if (centerHot || !hot)
        {
            float capSize = _size * 0.15f;
            if (_layout)
            {
                AddControl(Handle.Center, DistanceToCube(_pos, _rot, capSize));
                return;
            }
            var color = Setup(Handle.Center, ProportionalColor, out _);
            if (IsHovering(Handle.Center)) capSize *= HoverExtraScale;
            Cube(_pos, _rot, capSize, color);
        }
    }

    // ---------- arrastrar ----------

    /// <summary>Empieza a arrastrar el control que hay bajo el ratón. False si no hay ninguno.</summary>
    public bool BeginDrag(ScenePiece data, Ray ray, Vector2 mouse)
    {
        if (Hovered == Handle.None || CurrentMode == Mode.View) return false;
        _active = Hovered;
        _startPosition = data.position;
        _startRotation = Quaternion.Euler(data.rotation);
        _startScale = data.scale;
        _startHandlePos = _pos;
        _startHandleRot = _dragHandleRot = _rot;
        _startMouse = _lastMouse = mouse;
        _moveDelta = Vector3.zero;
        _scaleFactor = 1f;
        _rotationDist = 0f;
        _freeRotation = Quaternion.identity;
        var eye = _camera.transform;
        switch (CurrentMode)
        {
            case Mode.Move:
                if (_active is Handle.X or Handle.Y or Handle.Z)
                {
                    _axisDir = _rot * AxisVector((int)_active - (int)Handle.X);
                    _axisParam = AxisParam(_pos, _axisDir, ray) ?? 0f;
                }
                else
                {
                    if (_active == Handle.Center) _planeNormal = eye.forward;
                    else
                    {
                        int i = PlaneIndex(_active);
                        _planeA = _rot * AxisVector(i);
                        _planeB = _rot * AxisVector((i + 1) % 3);
                        _planeNormal = _rot * AxisVector((i + 2) % 3);
                    }
                    _startHit = PlaneHit(_pos, _planeNormal, ray) ?? _pos;
                }
                break;
            case Mode.Rotate:
                if (_active == Handle.Center) break;
                bool camera = _active == Handle.CameraAxis;
                _ringAxis = camera ? eye.forward : _rot * AxisVector((int)_active - (int)Handle.X);
                float radius = camera ? _size * CameraRingSize : _size;
                bool cutoff = !camera && Mathf.Abs(Vector3.Dot(eye.forward, _ringAxis)) <= .999f;
                _ringStart = cutoff
                    ? ClosestPointToArc(_pos, _ringAxis, Vector3.Cross(_ringAxis, eye.forward).normalized, 180f, radius, mouse)
                    : ClosestPointToArc(_pos, _ringAxis, AnyPerpendicular(_ringAxis), 360f, radius, mouse);
                break;
            case Mode.Scale:
                _axisDir = _active == Handle.Center ? (eye.right + eye.up).normalized : _rot * AxisVector((int)_active - (int)Handle.X);
                break;
        }
        return true;
    }

    /// <summary>Aplica el arrastre a la pieza (posición, giro o tamaño, según el modo). Ctrl: en pasos.</summary>
    public void Drag(ScenePiece data, Ray ray, Vector2 mouse, bool snap)
    {
        if (_active == Handle.None) return;
        _snapping = snap;
        switch (CurrentMode)
        {
            case Mode.Move:
                DragMove(ray, snap);
                data.position = _startPosition + _moveDelta;
                break;
            case Mode.Rotate:
                var delta = DragRotate(mouse, snap);
                _dragHandleRot = delta * _startHandleRot;
                data.rotation = (delta * _startRotation).eulerAngles;
                data.position = Pivot == PivotMode.Center
                    ? _startHandlePos + delta * (_startPosition - _startHandlePos)
                    : _startPosition;
                break;
            case Mode.Scale:
                // SliderScale: 1 + lo que se ha movido el ratón a lo largo del eje, en tamaños del control.
                float dist = LineTranslation(_startMouse, mouse, _startHandlePos, _axisDir) / _size;
                if (_active != Handle.Center) dist += 1f;
                if (snap) dist = Snap(dist, ScaleSnap);
                if (_active == Handle.Center) dist += 1f;
                float scale = Mathf.Clamp(_startScale * dist, MinScale, MaxScale);
                _scaleFactor = scale / _startScale;
                data.scale = scale;
                data.position = Pivot == PivotMode.Center
                    ? _startHandlePos + (_startPosition - _startHandlePos) * _scaleFactor
                    : _startPosition;
                break;
        }
        _lastMouse = mouse;
    }

    void DragMove(Ray ray, bool snap)
    {
        if (_active is Handle.X or Handle.Y or Handle.Z)
        {
            // El punto del eje más cercano al rayo del ratón, menos donde se agarró.
            if (AxisParam(_startHandlePos, _axisDir, ray) is not float s) return;
            float d = s - _axisParam;
            if (snap) d = Snap(d, MoveSnap);
            _moveDelta = _axisDir * d;
            return;
        }
        if (PlaneHit(_startHandlePos, _planeNormal, ray) is not Vector3 hit) return;
        var v = hit - _startHit;
        if (_active == Handle.Center)
        {
            if (snap) v = new Vector3(Snap(v.x, MoveSnap), Snap(v.y, MoveSnap), Snap(v.z, MoveSnap));
            _moveDelta = v;
            return;
        }
        float da = Vector3.Dot(v, _planeA), db = Vector3.Dot(v, _planeB);
        if (snap)
        {
            da = Snap(da, MoveSnap);
            db = Snap(db, MoveSnap);
        }
        _moveDelta = _planeA * da + _planeB * db;
    }

    // El giro desde que se empezó a arrastrar, en el mundo.
    Quaternion DragRotate(Vector2 mouse, bool snap)
    {
        if (_active == Handle.Center)
        {
            // FreeRotate: tantos grados como puntos se mueve el ratón, alrededor de la perpendicular en pantalla.
            var delta = (mouse - _lastMouse) / _px;
            if (delta.sqrMagnitude > 0f)
            {
                var eye = _camera.transform;
                var axis = eye.right * delta.y - eye.up * delta.x;
                _freeRotation = Quaternion.AngleAxis(delta.magnitude, axis.normalized) * _freeRotation;
            }
            return _freeRotation;
        }
        // Disc: lo que se mueve el ratón por la tangente del aro donde se agarró; un tamaño del control, 30°.
        var tangent = Vector3.Cross(_ringAxis, _startHandlePos - _ringStart).normalized;
        float radius = _active == Handle.CameraAxis ? _size * CameraRingSize : _size;
        _rotationDist = LineTranslation(_startMouse, mouse, _ringStart, tangent) / radius * 30f;
        if (snap) _rotationDist = Snap(_rotationDist, RotateSnap);
        return Quaternion.AngleAxis(-_rotationDist, _ringAxis);
    }

    public void EndDrag()
    {
        _active = Handle.None;
        _snapping = false;
    }

    static float Snap(float value, float step) => step > 0f ? Mathf.Round(value / step) * step : value;

    // HandleUtility.CalcLineTranslation: lo que avanza el ratón (en pantalla) a lo largo de esa dirección, en metros.
    float LineTranslation(Vector2 from, Vector2 to, Vector3 origin, Vector3 direction)
    {
        float invert = Vector3.Dot(direction, _camera.transform.forward) < 0f ? -1f : 1f;
        if (_toCanvas(origin) is not Vector2 p1 || _toCanvas(origin + direction * invert) is not Vector2 p2) return 0f;
        var d = p2 - p1;
        if (d.sqrMagnitude < 1e-8f) return 0f;
        return Vector2.Dot(to - from, d) / d.sqrMagnitude * invert;
    }

    // Dónde (en metros a lo largo del eje que pasa por origin) queda el punto del eje más cercano al rayo.
    static float? AxisParam(Vector3 origin, Vector3 axis, Ray ray)
    {
        var w0 = origin - ray.origin;
        float b = Vector3.Dot(axis, ray.direction);
        float denom = 1f - b * b;
        if (denom < 1e-4f) return null; // el eje apunta a la cámara
        float d = Vector3.Dot(axis, w0), e = Vector3.Dot(ray.direction, w0);
        return (b * e - d) / denom;
    }

    static Vector3? PlaneHit(Vector3 origin, Vector3 normal, Ray ray)
    {
        var plane = new Plane(normal, origin);
        return plane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : null;
    }

    static Vector3 AnyPerpendicular(Vector3 axis) =>
        Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;

    // ---------- elegir con el ratón ----------

    // HandleUtility.AddControl: se queda el más cercano; a igual distancia, el último.
    void AddControl(Handle handle, float distance)
    {
        if (distance > _nearest) return;
        _nearest = distance;
        _nearestHandle = handle;
    }

    float DistanceToLine(Vector3 a, Vector3 b)
    {
        if (_mouse is not Vector2 m || _toCanvas(a) is not Vector2 pa || _toCanvas(b) is not Vector2 pb) return float.MaxValue;
        return DistanceToSegment(m, pa, pb);
    }

    float DistanceToPolygon(List<Vector2> points)
    {
        if (_mouse is not Vector2 m || points == null) return float.MaxValue;
        if (Inside(m, points)) return 0f;
        float best = float.MaxValue;
        for (int i = 0; i < points.Count; i++) best = Mathf.Min(best, DistanceToSegment(m, points[i], points[(i + 1) % points.Count]));
        return best;
    }

    float DistanceToCone(Vector3 center, Vector3 dir, float size) => DistanceToPolygon(ConeOutline(center, dir, size));

    float DistanceToCube(Vector3 center, Quaternion rotation, float size) => DistanceToPolygon(CubeOutline(center, rotation, size));

    // Un círculo relleno de cara a la cámara: 0 dentro (HandleUtility.DistanceToCircle).
    float DistanceToCircle(Vector3 center, float radius)
    {
        if (_mouse is not Vector2 m || _toCanvas(center) is not Vector2 c ||
            _toCanvas(center + _camera.transform.right * radius) is not Vector2 edge) return float.MaxValue;
        return Mathf.Max(0f, Vector2.Distance(m, c) - Vector2.Distance(c, edge));
    }

    float DistanceToArc(Vector3 center, Vector3 normal, Vector3 from, float angle, float radius)
    {
        if (_mouse is not Vector2 m) return float.MaxValue;
        ArcPoints(center, normal, from, angle, radius);
        float best = float.MaxValue;
        for (int i = 0; i + 1 < _world.Count; i++)
            if (_toCanvas(_world[i]) is Vector2 a && _toCanvas(_world[i + 1]) is Vector2 b)
                best = Mathf.Min(best, DistanceToSegment(m, a, b));
        return best;
    }

    // El punto del aro más cercano al ratón en pantalla (HandleUtility.ClosestPointToArc / ToDisc).
    Vector3 ClosestPointToArc(Vector3 center, Vector3 normal, Vector3 from, float angle, float radius, Vector2 mouse)
    {
        ArcPoints(center, normal, from, angle, radius);
        var best = _world.Count > 0 ? _world[0] : center;
        float bestDistance = float.MaxValue;
        for (int i = 0; i + 1 < _world.Count; i++)
        {
            if (_toCanvas(_world[i]) is not Vector2 a || _toCanvas(_world[i + 1]) is not Vector2 b) continue;
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(mouse - a, ab) / ab.sqrMagnitude);
            float distance = Vector2.Distance(mouse, a + ab * t);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = center + (Vector3.Lerp(_world[i], _world[i + 1], t) - center).normalized * radius;
        }
        return best;
    }

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = ab.sqrMagnitude < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    static bool Inside(Vector2 p, List<Vector2> polygon)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
        }
        return inside;
    }

    // ---------- dibujar ----------

    void Line(Vector3 a, Vector3 b, Color color, float thicknessPoints)
    {
        if (_toCanvas(a) is Vector2 pa && _toCanvas(b) is Vector2 pb) _lines.Add(pa, pb, color, thicknessPoints * _px);
    }

    // Un rectángulo (centro ± u ± v) en pantalla; null si alguna esquina queda detrás de la cámara.
    void Rectangle(Vector3 center, Vector3 u, Vector3 v, out List<Vector2> corners)
    {
        corners = null;
        var points = new List<Vector2>(4);
        foreach (var corner in new[] { center + u + v, center - u + v, center - u - v, center + u - v })
        {
            if (_toCanvas(corner) is not Vector2 p) return;
            points.Add(p);
        }
        corners = points;
    }

    void Fill(List<Vector2> points, Color color)
    {
        if (points != null) _lines.AddPolygon(points, color);
    }

    void Outline(List<Vector2> points, Color color, float thicknessPoints)
    {
        if (points == null) return;
        for (int i = 0; i < points.Count; i++) _lines.Add(points[i], points[(i + 1) % points.Count], color, thicknessPoints * _px);
    }

    void ArcPoints(Vector3 center, Vector3 normal, Vector3 from, float angle, float radius)
    {
        _world.Clear();
        int segments = Mathf.Max(2, Mathf.CeilToInt(DiscSegments * Mathf.Abs(angle) / 360f));
        for (int i = 0; i <= segments; i++)
            _world.Add(center + Quaternion.AngleAxis(angle * i / segments, normal) * from * radius);
    }

    void Arc(Vector3 center, Vector3 normal, Vector3 from, float angle, float radius, Color color, float thickness)
    {
        ArcPoints(center, normal, from, angle, radius);
        for (int i = 0; i + 1 < _world.Count; i++) Line(_world[i], _world[i + 1], color, thickness);
    }

    void WireDisc(Vector3 center, Vector3 normal, float radius, Color color, float thickness) =>
        Arc(center, normal, AnyPerpendicular(normal), 360f, radius, color, thickness);

    // Un quesito relleno, en trozos de 90° como mucho para que cada uno sea convexo.
    void SolidArc(Vector3 center, Vector3 normal, Vector3 from, float angle, float radius, Color color)
    {
        if (_toCanvas(center) is not Vector2 c) return;
        int pieces = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(angle) / 90f));
        for (int piece = 0; piece < pieces; piece++)
        {
            float a0 = angle * piece / pieces, a1 = angle * (piece + 1) / pieces;
            ArcPoints(center, normal, Quaternion.AngleAxis(a0, normal) * from, a1 - a0, radius);
            _poly.Clear();
            _poly.Add(c);
            foreach (var point in _world)
            {
                if (_toCanvas(point) is not Vector2 p) return;
                _poly.Add(p);
            }
            _lines.AddPolygon(_poly, color);
        }
    }

    void SolidDisc(Vector3 center, Vector3 normal, float radius, Color color) =>
        SolidArc(center, normal, AnyPerpendicular(normal), 360f, radius, color);

    // La silueta de un cono (la punta hacia dir) de largo size, centrado en center.
    List<Vector2> ConeOutline(Vector3 center, Vector3 dir, float size)
    {
        var points = new List<Vector2>(ConeSegments + 1);
        if (_toCanvas(center + dir * (size * 0.5f)) is not Vector2 tip) return null;
        points.Add(tip);
        var u = AnyPerpendicular(dir);
        var v = Vector3.Cross(dir, u);
        var baseCenter = center - dir * (size * 0.5f);
        float radius = size * 0.35f;
        for (int i = 0; i < ConeSegments; i++)
        {
            float a = i * Mathf.PI * 2f / ConeSegments;
            if (_toCanvas(baseCenter + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius) is not Vector2 p) return null;
            points.Add(p);
        }
        return ConvexHull(points);
    }

    void Cone(Vector3 center, Vector3 dir, float size, Color color) => Fill(ConeOutline(center, dir, size), color);

    static readonly Vector3[] CubeCorners =
    {
        new(-1, -1, -1), new(1, -1, -1), new(1, 1, -1), new(-1, 1, -1),
        new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1),
    };

    static readonly int[][] CubeFaces =
    {
        new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 },
        new[] { 1, 2, 6, 5 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 },
    };

    static readonly Vector3[] CubeNormals =
    {
        Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.down, Vector3.up,
    };

    List<Vector2> CubeOutline(Vector3 center, Quaternion rotation, float size)
    {
        var points = new List<Vector2>(8);
        foreach (var corner in CubeCorners)
        {
            if (_toCanvas(center + rotation * corner * (size * 0.5f)) is not Vector2 p) return null;
            points.Add(p);
        }
        return ConvexHull(points);
    }

    // Un cubo de arista size: sus caras de delante, con un poco de sombra para que se vea el volumen.
    void Cube(Vector3 center, Quaternion rotation, float size, Color color)
    {
        var toEye = (_camera.transform.position - center).normalized;
        for (int f = 0; f < 6; f++)
        {
            var normal = rotation * CubeNormals[f];
            float facing = Vector3.Dot(normal, toEye);
            if (facing <= 0f) continue;
            _poly.Clear();
            foreach (int index in CubeFaces[f])
            {
                if (_toCanvas(center + rotation * CubeCorners[index] * (size * 0.5f)) is not Vector2 p) return;
                _poly.Add(p);
            }
            float shade = Mathf.Lerp(0.7f, 1f, facing);
            _lines.AddPolygon(_poly, new Color(color.r * shade, color.g * shade, color.b * shade, color.a));
        }
    }

    // La envolvente convexa (cadena monótona), en orden alrededor del borde.
    static List<Vector2> ConvexHull(List<Vector2> points)
    {
        if (points == null || points.Count < 3) return points;
        points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        var hull = new List<Vector2>(points.Count + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            int start = hull.Count;
            for (int k = 0; k < points.Count; k++)
            {
                var p = points[pass == 0 ? k : points.Count - 1 - k];
                while (hull.Count >= start + 2 && Cross(hull[^2], hull[^1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull;
    }

    static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
}
