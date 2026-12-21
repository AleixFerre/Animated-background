using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lo que dibujan los controles en pantalla (<see cref="SceneEditorGizmo"/>) en un lienzo: rayas (un rectángulo fino
/// entre dos puntos) y polígonos rellenos y convexos (puntas de flecha, cubos, cuadrados de plano, el quesito al
/// girar). Se pintan en el orden en que se añaden: lo último, encima.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class GizmoLines : MaskableGraphic
{
    readonly List<Vector2> _points = new();
    // Cada figura: dónde empiezan sus puntos, cuántos son, el color y el grosor (0: polígono relleno).
    readonly List<(int start, int count, Color color, float width)> _shapes = new();

    public void Clear()
    {
        _points.Clear();
        _shapes.Clear();
    }

    public void Add(Vector2 a, Vector2 b, Color color, float width)
    {
        _shapes.Add((_points.Count, 2, color, width));
        _points.Add(a);
        _points.Add(b);
    }

    /// <summary>Un polígono convexo relleno (los puntos, en orden alrededor del borde).</summary>
    public void AddPolygon(IReadOnlyList<Vector2> points, Color color)
    {
        if (points.Count < 3) return;
        _shapes.Add((_points.Count, points.Count, color, 0f));
        for (int i = 0; i < points.Count; i++) _points.Add(points[i]);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        foreach (var (start, count, color, width) in _shapes)
        {
            int first = vh.currentVertCount;
            if (width > 0f)
            {
                var a = _points[start];
                var b = _points[start + 1];
                var direction = b - a;
                if (direction.sqrMagnitude < 1e-6f) continue;
                var normal = new Vector2(-direction.y, direction.x).normalized * (width * 0.5f);
                vh.AddVert(a - normal, color, Vector4.zero);
                vh.AddVert(a + normal, color, Vector4.zero);
                vh.AddVert(b + normal, color, Vector4.zero);
                vh.AddVert(b - normal, color, Vector4.zero);
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first, first + 2, first + 3);
                continue;
            }
            for (int i = 0; i < count; i++) vh.AddVert(_points[start + i], color, Vector4.zero);
            for (int i = 1; i < count - 1; i++) vh.AddTriangle(first, first + i, first + i + 1);
        }
    }
}
