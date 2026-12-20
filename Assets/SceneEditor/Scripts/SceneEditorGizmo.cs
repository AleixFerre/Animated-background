using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Los controles en pantalla de la pieza elegida en el editor de escenas (<see cref="SceneEditorController"/>):
///   Mover    tres flechas por los ejes del mundo (rojo x, menta y, azul z): se arrastra a lo largo de una.
///   Girar    tres aros, uno por eje: se arrastra por el aro.
///   Escalar  un tirador en diagonal: hacia fuera más grande, hacia dentro más pequeña.
/// Se dibujan en el lienzo del editor (solo en la ventana, nunca en la videollamada) proyectando sus puntos
/// 3D con la cámara de la escena, y se eligen por cercanía en pantalla.
/// </summary>
public sealed class SceneEditorGizmo
{
    public enum Mode { Move, Rotate, Scale }

    public enum Handle { None, X, Y, Z, Scale }

    static readonly Color AxisX = new Color32(0xF0, 0x6B, 0x6B, 0xFF);
    static readonly Color AxisY = new Color32(0x8F, 0xF0, 0xC8, 0xFF);
    static readonly Color AxisZ = new Color32(0x7A, 0xA8, 0xF0, 0xFF);
    static readonly Color ScaleColor = new Color32(0xE8, 0xE6, 0xE3, 0xFF);
    static readonly Color Hover = new Color32(0xFF, 0xE5, 0x8A, 0xFF);

    const float Width = 2.5f, HoverWidth = 4f; // en unidades del lienzo (960×540)
    const float PickDistance = 10f;
    const int RingSegments = 48;

    public Mode CurrentMode = Mode.Move;
    public Handle Hovered { get; private set; }
    public bool Dragging => _active != Handle.None;

    readonly GizmoLines _lines;
    readonly Func<Vector3, Vector2?> _toCanvas;

    // Lo que se dibujó en el último fotograma, para elegir con el ratón.
    readonly List<(Vector2 a, Vector2 b, Handle handle)> _segments = new();

    Transform _target;
    Camera _camera;

    Handle _active = Handle.None;
    Vector3 _startPosition, _startHit, _startDir;
    Quaternion _startRotation;
    float _startScale, _startAxisParam;
    Vector2 _startMouse;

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

    // Largo de flechas y radio de aros: siempre del mismo tamaño en pantalla.
    float Size => Vector3.Distance(_camera.transform.position, _target.position) *
                  Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.3f;

    static Vector3 Axis(Handle handle) => handle switch
    {
        Handle.X => Vector3.right,
        Handle.Y => Vector3.up,
        _ => Vector3.forward,
    };

    static Color ColorOf(Handle handle) => handle switch
    {
        Handle.X => AxisX,
        Handle.Y => AxisY,
        Handle.Z => AxisZ,
        _ => ScaleColor,
    };

    /// <summary>Redibuja los controles alrededor de esa pieza (null: ninguna) y mira cuál toca el ratón.</summary>
    public void Update(Transform target, Camera camera, Vector2? mouse)
    {
        _target = target;
        _camera = camera;
        bool hadLines = _segments.Count > 0;
        _segments.Clear();
        _lines.Clear();
        if (target == null)
        {
            Hovered = Handle.None;
            if (hadLines) _lines.SetVerticesDirty(); // borrar lo que se dibujó; sin pieza no hay que redibujar
            return;
        }

        var pivot = target.position;
        float size = Size;
        switch (CurrentMode)
        {
            case Mode.Move:
                foreach (var handle in new[] { Handle.X, Handle.Y, Handle.Z })
                {
                    var axis = Axis(handle);
                    var tip = pivot + axis * size;
                    Segment(pivot, tip, handle);
                    // Punta de flecha: dos rayitas hacia atrás, en el plano que mejor se ve.
                    var side = Vector3.Cross(axis, _camera.transform.forward).normalized * (size * 0.08f);
                    Segment(tip, tip - axis * (size * 0.16f) + side, handle);
                    Segment(tip, tip - axis * (size * 0.16f) - side, handle);
                }
                break;
            case Mode.Rotate:
                foreach (var handle in new[] { Handle.X, Handle.Y, Handle.Z })
                {
                    var axis = Axis(handle);
                    var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
                    var v = Vector3.Cross(axis, u);
                    for (int i = 0; i < RingSegments; i++)
                    {
                        float a0 = i * Mathf.PI * 2f / RingSegments, a1 = (i + 1) * Mathf.PI * 2f / RingSegments;
                        Segment(pivot + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * size,
                            pivot + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * size, handle);
                    }
                }
                break;
            case Mode.Scale:
                var diagonal = (_camera.transform.right + _camera.transform.up).normalized;
                var end = pivot + diagonal * size;
                Segment(pivot, end, Handle.Scale);
                var square = (_camera.transform.right - _camera.transform.up).normalized * (size * 0.07f);
                var across = (_camera.transform.right + _camera.transform.up).normalized * (size * 0.07f);
                Segment(end - square - across, end + square - across, Handle.Scale);
                Segment(end + square - across, end + square + across, Handle.Scale);
                Segment(end + square + across, end - square + across, Handle.Scale);
                Segment(end - square + across, end - square - across, Handle.Scale);
                break;
        }

        Hovered = _active != Handle.None ? _active : mouse.HasValue ? Pick(mouse.Value) : Handle.None;
        foreach (var (a, b, handle) in _segments)
            _lines.Add(a, b, handle == Hovered ? Hover : ColorOf(handle), handle == Hovered ? HoverWidth : Width);
        _lines.SetVerticesDirty();
    }

    void Segment(Vector3 a, Vector3 b, Handle handle)
    {
        var pa = _toCanvas(a);
        var pb = _toCanvas(b);
        if (pa.HasValue && pb.HasValue) _segments.Add((pa.Value, pb.Value, handle));
    }

    Handle Pick(Vector2 mouse)
    {
        var best = Handle.None;
        float bestDistance = PickDistance;
        foreach (var (a, b, handle) in _segments)
        {
            float distance = DistanceToSegment(mouse, a, b);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = handle;
        }
        return best;
    }

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    // ---------- arrastrar ----------

    /// <summary>Empieza a arrastrar el control que hay bajo el ratón. False si no hay ninguno.</summary>
    public bool BeginDrag(ScenePiece data, Ray ray, Vector2 mouse)
    {
        if (Hovered == Handle.None || _target == null) return false;
        _active = Hovered;
        _startPosition = data.position;
        _startRotation = Quaternion.Euler(data.rotation);
        _startScale = data.scale;
        _startMouse = mouse;
        var axis = Axis(_active);
        if (CurrentMode == Mode.Move) _startAxisParam = AxisParam(_startPosition, axis, ray) ?? 0f;
        if (CurrentMode == Mode.Rotate)
        {
            _startHit = PlaneHit(_startPosition, axis, ray) ?? _startPosition;
            _startDir = _startHit - _startPosition;
        }
        return true;
    }

    /// <summary>Aplica el arrastre a la pieza (posición, giro o tamaño, según el modo).</summary>
    public void Drag(ScenePiece data, Ray ray, Vector2 mouse)
    {
        if (_active == Handle.None) return;
        var axis = Axis(_active);
        switch (CurrentMode)
        {
            case Mode.Move:
                // El punto del eje más cercano al rayo del ratón, menos donde se agarró.
                if (AxisParam(_startPosition, axis, ray) is float s) data.position = _startPosition + axis * (s - _startAxisParam);
                break;
            case Mode.Rotate:
                float angle;
                // De canto el aro no da un plano útil: entonces gira con el movimiento horizontal.
                if (PlaneHit(_startPosition, axis, ray) is Vector3 hit && Mathf.Abs(Vector3.Dot(ray.direction, axis)) > 0.15f &&
                    _startDir.sqrMagnitude > 1e-6f)
                    angle = Vector3.SignedAngle(_startDir, hit - _startPosition, axis);
                else angle = (mouse.x - _startMouse.x) * 0.5f;
                data.rotation = (Quaternion.AngleAxis(angle, axis) * _startRotation).eulerAngles;
                break;
            case Mode.Scale:
                // Hacia la diagonal del tirador (arriba a la derecha), más grande.
                float along = Vector2.Dot(mouse - _startMouse, new Vector2(1f, 1f).normalized);
                data.scale = _startScale * Mathf.Exp(along / 120f);
                break;
        }
    }

    public void EndDrag() => _active = Handle.None;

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
}
