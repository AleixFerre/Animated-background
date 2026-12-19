using UnityEngine;

// Deforms the jellyfish bell mesh with the pulse: on contraction the rim and the lower bell
// pull in towards the axis (most at the margin, nothing at the apex) and the dome gets a
// little taller and narrower, then it relaxes back. Works on a copy of the mesh, in the
// mesh's local space (Y = bell axis, origin at the centre of the dome's base). The model
// must be imported with Read/Write enabled. Tentacles ask Deform() where their rim anchors are.
[DefaultExecutionOrder(-5)]
public class JellyfishBell : MonoBehaviour
{
    [SerializeField] MeshFilter bellMesh;
    [SerializeField] JellyfishDrift drift;
    [SerializeField] float apexHeight = 0.64f;            // local Y of the top of the dome
    [SerializeField] float rimInward = 0.26f;             // radius lost at the margin at full contraction
    [SerializeField] float domeStretch = 0.12f;           // relative height gained at full contraction
    [SerializeField] float marginLift = 0.06f;            // metres the margin rises when it closes

    Mesh _mesh;
    Vector3[] _rest;
    Vector3[] _deformed;
    float _applied = -1f;

    public Transform Space => bellMesh != null ? bellMesh.transform : transform;
    public float Contraction => drift != null ? drift.Contraction : 0f;

    void Start()
    {
        if (bellMesh == null) return;
        _mesh = Instantiate(bellMesh.sharedMesh);
        _mesh.name = bellMesh.sharedMesh.name + " (pulsing)";
        _mesh.MarkDynamic();
        _rest = _mesh.vertices;
        _deformed = new Vector3[_rest.Length];
        bellMesh.sharedMesh = _mesh;
        // Room for the deformation so the bell is never culled early.
        var bounds = _mesh.bounds;
        bounds.Expand(0.3f);
        _mesh.bounds = bounds;
    }

    void LateUpdate()
    {
        if (_mesh == null) return;
        var c = Contraction;
        if (Mathf.Abs(c - _applied) < 0.002f) return;
        _applied = c;
        for (var i = 0; i < _rest.Length; i++) _deformed[i] = Deform(_rest[i], c);
        _mesh.vertices = _deformed;
    }

    public Vector3 Deform(Vector3 p) => Deform(p, Contraction);

    // Margin weight: 1 at and below the dome's base, falling to 0 at the apex.
    public Vector3 Deform(Vector3 p, float c)
    {
        var h = Mathf.Clamp01(p.y / apexHeight);
        var margin = Mathf.Pow(1f - h, 1.6f);
        var radial = new Vector2(p.x, p.z);
        var r = radial.magnitude;
        var shrink = r > 1e-5f ? Mathf.Max(0f, r - rimInward * c * margin) / r : 1f;
        var y = p.y >= 0f ? p.y * (1f + domeStretch * c * (1f - margin * 0.5f)) : p.y;
        y += marginLift * c * margin;
        return new Vector3(p.x * shrink, y, p.z * shrink);
    }
}
