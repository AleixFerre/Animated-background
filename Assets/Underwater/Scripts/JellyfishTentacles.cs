using UnityEngine;

// Rope-like jellyfish tentacles and oral arms: each LineRenderer in `lines` is a Verlet chain
// hanging from an anchor on the bell (local to the bell mesh, moved with the pulse through
// JellyfishBell.Deform), simulated in world space so the chains lag behind the body, trail
// after each surge and drift in a gentle current. Fixed substeps keep it stable at any
// frame rate; the anchor is interpolated across the substeps of a frame.
[DefaultExecutionOrder(0)]
public class JellyfishTentacles : MonoBehaviour
{
    [SerializeField] JellyfishBell bell;
    [SerializeField] LineRenderer[] lines;
    [SerializeField] Vector3[] anchors;           // bell-mesh local space
    [SerializeField] float[] lengths;
    [SerializeField] int points = 16;

    [Header("Water")]
    [SerializeField] float stepRate = 120f;        // substeps per second
    [SerializeField] float drag = 2.2f;            // 1/s, velocity damping
    [SerializeField] float sink = 0.9f;            // m/s², tentacles slightly heavier than water
    [SerializeField] float stiffness = 6f;         // 1/s², pull back towards hanging along the bell's axis
    [SerializeField] float currentStrength = 0.35f; // m/s², slow sideways current
    [SerializeField] float currentPeriod = 6f;
    [SerializeField] int iterations = 6;

    Vector3[][] _pos;
    Vector3[][] _prev;
    Vector3[] _lastAnchor;
    Vector3[] _anchorNow;
    float[] _segment;
    float _accumulator;

    void Start()
    {
        var count = lines != null ? lines.Length : 0;
        _pos = new Vector3[count][];
        _prev = new Vector3[count][];
        _lastAnchor = new Vector3[count];
        _anchorNow = new Vector3[count];
        _segment = new float[count];
        var space = bell.Space;
        var down = -space.up;
        for (var i = 0; i < count; i++)
        {
            _pos[i] = new Vector3[points];
            _prev[i] = new Vector3[points];
            _segment[i] = lengths[i] / (points - 1);
            var a = space.TransformPoint(bell.Deform(anchors[i]));
            _lastAnchor[i] = a;
            for (var k = 0; k < points; k++)
                _pos[i][k] = _prev[i][k] = a + down * (_segment[i] * k);
            lines[i].useWorldSpace = true;
            lines[i].positionCount = points;
            lines[i].SetPositions(_pos[i]);
        }
    }

    void LateUpdate()
    {
        if (_pos == null || bell == null) return;
        var space = bell.Space;
        var down = -space.up;
        var count = _pos.Length;
        var anchorNow = _anchorNow;
        for (var i = 0; i < count; i++) anchorNow[i] = space.TransformPoint(bell.Deform(anchors[i]));

        var h = 1f / stepRate;
        _accumulator = Mathf.Min(_accumulator + Time.deltaTime, 0.1f);
        var steps = Mathf.FloorToInt(_accumulator / h);
        _accumulator -= steps * h;
        var damping = Mathf.Exp(-drag * h);
        var t0 = Time.time - steps * h;

        for (var s = 1; s <= steps; s++)
        {
            var f = s / (float)steps;
            var time = t0 + s * h;
            for (var i = 0; i < count; i++)
            {
                var p = _pos[i];
                var q = _prev[i];
                var anchor = Vector3.Lerp(_lastAnchor[i], anchorNow[i], f);
                var seg = _segment[i];
                // Current: slow, different per tentacle, stronger towards the tip.
                var phase = time * Mathf.PI * 2f / currentPeriod + i * 1.7f;
                var current = new Vector3(Mathf.Sin(phase), 0f, Mathf.Cos(phase * 0.77f + 0.5f)) * currentStrength;

                p[0] = q[0] = anchor;
                for (var k = 1; k < p.Length; k++)
                {
                    var along = k / (float)(p.Length - 1);
                    var velocity = (p[k] - q[k]) * damping;
                    var rest = p[k - 1] + down * seg;            // where it would hang
                    var accel = Vector3.down * sink + (rest - p[k]) * stiffness + current * along;
                    q[k] = p[k];
                    p[k] += velocity + accel * (h * h);
                }
                for (var it = 0; it < iterations; it++)
                {
                    p[0] = anchor;
                    for (var k = 1; k < p.Length; k++)
                    {
                        var d = p[k] - p[k - 1];
                        var len = d.magnitude;
                        if (len < 1e-6f) continue;
                        var error = (len - seg) / len;
                        // The point nearer the anchor moves less; the anchor does not move.
                        if (k == 1) p[k] -= d * error;
                        else
                        {
                            p[k - 1] += d * (error * 0.5f);
                            p[k] -= d * (error * 0.5f);
                        }
                    }
                }
            }
        }
        for (var i = 0; i < count; i++)
        {
            _lastAnchor[i] = anchorNow[i];
            if (steps == 0) _pos[i][0] = anchorNow[i];
            lines[i].SetPositions(_pos[i]);
        }
    }
}
