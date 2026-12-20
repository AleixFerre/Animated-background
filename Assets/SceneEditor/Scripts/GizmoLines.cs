using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Rayas de colores en un lienzo: cada una es un rectángulo fino entre dos puntos.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class GizmoLines : MaskableGraphic
{
    readonly List<(Vector2 a, Vector2 b, Color color, float width)> _lines = new();

    public void Clear() => _lines.Clear();

    public void Add(Vector2 a, Vector2 b, Color color, float width) => _lines.Add((a, b, color, width));

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        foreach (var (a, b, color, width) in _lines)
        {
            var direction = b - a;
            if (direction.sqrMagnitude < 1e-6f) continue;
            var normal = new Vector2(-direction.y, direction.x).normalized * (width * 0.5f);
            int start = vh.currentVertCount;
            vh.AddVert(a - normal, color, Vector4.zero);
            vh.AddVert(a + normal, color, Vector4.zero);
            vh.AddVert(b + normal, color, Vector4.zero);
            vh.AddVert(b - normal, color, Vector4.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
