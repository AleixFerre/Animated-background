using UnityEngine;

// One aurora band: a continuous vertical ribbon whose foot follows a curved path across the
// sky (a Catmull-Rom spline through `path`, in XZ, at `baseHeight`). The path undulates slowly
// sideways and the lower edge and height breathe with Perlin noise, so the band sweeps and
// folds like the real thing. Seen in perspective, the near parts rise out of the top of the
// frame and the far parts sink to the horizon. The soft veil, faint streaks and the
// green-to-magenta gradient come from the AnimatedBackground/AuroraRibbon shader; where the
// band runs towards the camera it is seen edge-on and gets brighter, like a real fold.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AuroraCurtain : MonoBehaviour
{
    [Header("Shape")]
    [Tooltip("Control points of the band's foot, x/z in local space.")]
    [SerializeField] Vector2[] path = { new(-800f, 1200f), new(0f, 800f), new(800f, 1200f) };
    [SerializeField] float baseHeight = 60f;
    [SerializeField] float height = 300f;
    [SerializeField, Range(0f, 0.6f)] float heightVariation = 0.3f;
    [SerializeField] float baseVariation = 15f;
    [SerializeField, Range(16, 600)] int segments = 320;

    [Header("Motion")]
    [Tooltip("Sideways undulation of the band, in world units.")]
    [SerializeField] float wobble = 60f;
    [SerializeField] float wobbleCycles = 2.5f;
    [SerializeField] float wobbleSpeed = 0.02f;

    [Header("Light")]
    [SerializeField, ColorUsage(false, true)] Color tint = Color.white;
    [SerializeField, Range(0f, 1f)] float flicker = 0.45f;
    [SerializeField] float flickerSpeed = 0.12f;
    [SerializeField, Range(0f, 3f)] float foldBrightening = 0.5f;
    [SerializeField] float seed;

    Mesh _mesh;
    Vector3[] _vertices;
    Vector2[] _uvs;
    Color[] _colors;
    Vector3[] _foot;

    void OnEnable() => Pose(Application.isPlaying ? Time.time : 0f);

    void OnDisable()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
        _mesh = null;
    }

    void Update()
    {
        if (Application.isPlaying) Pose(Time.time);
    }

    void EnsureMesh()
    {
        var vertexCount = (segments + 1) * 2;
        if (_mesh != null && _vertices != null && _vertices.Length == vertexCount) return;

        if (_mesh == null)
        {
            // Generated, never saved: the scene only stores the parameters.
            _mesh = new Mesh { name = "AuroraRibbon", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
        }
        _mesh.Clear();
        _vertices = new Vector3[vertexCount];
        _uvs = new Vector2[vertexCount];
        _colors = new Color[vertexCount];
        _foot = new Vector3[segments + 1];

        var triangles = new int[segments * 6];
        for (var i = 0; i < segments; i++)
        {
            var b = i * 2;
            var k = i * 6;
            triangles[k] = b;
            triangles[k + 1] = b + 1;
            triangles[k + 2] = b + 2;
            triangles[k + 3] = b + 2;
            triangles[k + 4] = b + 1;
            triangles[k + 5] = b + 3;
        }
        _mesh.vertices = _vertices;
        _mesh.uv = _uvs;
        _mesh.colors = _colors;
        _mesh.triangles = triangles;
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    // Lays the band out for time t. Public so the scene builder can pose it in edit mode.
    public void Pose(float t)
    {
        if (path == null || path.Length < 2) return;
        EnsureMesh();

        var phase = t * wobbleSpeed * Mathf.PI * 2f;
        var ds = 1f / segments;

        // Foot of the band: spline plus a slow sideways undulation.
        for (var i = 0; i <= segments; i++)
        {
            var s = i * ds;
            var p = Spline(s);
            var tangent = Spline(Mathf.Min(1f, s + ds)) - Spline(Mathf.Max(0f, s - ds));
            var side = new Vector2(-tangent.y, tangent.x).normalized;
            var a = s * wobbleCycles * Mathf.PI * 2f + phase;
            var offset = Mathf.Sin(a) * wobble + Mathf.Sin(a * 2.3f + 1.7f + phase * 0.6f) * wobble * 0.35f;
            p += side * offset;
            _foot[i] = new Vector3(p.x, 0f, p.y);
        }

        var camera = transform.InverseTransformPoint(Vector3.zero);
        var arc = 0f;
        var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        var max = new Vector3(float.MinValue, 0f, float.MinValue);

        for (var i = 0; i <= segments; i++)
        {
            var s = i * ds;
            var foot = _foot[i];
            if (i > 0) arc += Vector3.Distance(foot, _foot[i - 1]);

            var stretch = Mathf.PerlinNoise(seed + 40f + s * 4f, t * flickerSpeed * 0.7f);
            var h = height * (1f - heightVariation + heightVariation * 2f * stretch);
            var lift = (Mathf.PerlinNoise(seed + 80f + s * 6f, t * flickerSpeed * 0.5f) - 0.5f) * 2f * baseVariation;
            var bottom = baseHeight + lift;

            // Edge-on (band running towards the camera): we look through more of it.
            var dir = (_foot[Mathf.Min(segments, i + 1)] - _foot[Mathf.Max(0, i - 1)]).normalized;
            var view = (foot - camera);
            view.y = 0f;
            var edgeOn = Mathf.Abs(Vector3.Dot(dir, view.normalized));
            var edgeOn2 = edgeOn * edgeOn;
            var fold = 1f + foldBrightening * edgeOn2 * edgeOn2;

            var noise = Mathf.Clamp01((Mathf.PerlinNoise(seed + s * 7f, t * flickerSpeed) - 0.2f) / 0.6f);
            var brightness = (1f - flicker + flicker * noise) * fold;
            var endFade = Mathf.SmoothStep(0f, 1f, Mathf.Min(s, 1f - s) * 6f);
            var color = tint * (brightness * endFade);
            color.a = 1f;

            var v = i * 2;
            _vertices[v] = new Vector3(foot.x, bottom, foot.z);
            _vertices[v + 1] = new Vector3(foot.x, bottom + h, foot.z);
            // uv.x is arc length in km, so the streaks keep the same spacing everywhere.
            _uvs[v] = new Vector2(arc * 0.001f, 0f);
            _uvs[v + 1] = new Vector2(arc * 0.001f, 1f);
            _colors[v] = color;
            _colors[v + 1] = color;

            min = Vector3.Min(min, foot);
            max = Vector3.Max(max, foot);
        }

        _mesh.vertices = _vertices;
        _mesh.uv = _uvs;
        _mesh.colors = _colors;
        var top = baseHeight + baseVariation + height * (1f + heightVariation);
        min.y = baseHeight - baseVariation;
        max.y = top;
        var bounds = new Bounds();
        bounds.SetMinMax(min, max);
        bounds.Expand(20f);
        _mesh.bounds = bounds;
    }

    // Uniform Catmull-Rom through the path points, s in [0, 1].
    Vector2 Spline(float s)
    {
        var segmentsInPath = path.Length - 1;
        var f = Mathf.Clamp01(s) * segmentsInPath;
        var k = Mathf.Min(segmentsInPath - 1, Mathf.FloorToInt(f));
        var u = f - k;
        var p0 = path[Mathf.Max(0, k - 1)];
        var p1 = path[k];
        var p2 = path[k + 1];
        var p3 = path[Mathf.Min(path.Length - 1, k + 2)];
        var u2 = u * u;
        var u3 = u2 * u;
        return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
    }
}
