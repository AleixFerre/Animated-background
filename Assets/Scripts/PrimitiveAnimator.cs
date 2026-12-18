using UnityEngine;

// Animates a test background made of primitives: the ring of shapes orbits slowly,
// and each shape spins and bobs with its own phase so the motion never looks in sync.
public class PrimitiveAnimator : MonoBehaviour
{
    [SerializeField] Transform ring;
    [SerializeField] float ringDegreesPerSecond = 8f;
    [SerializeField] float spinDegreesPerSecond = 40f;
    [SerializeField] float bobHeight = 0.35f;
    [SerializeField] float bobSpeed = 0.8f;
    [SerializeField] int targetFrameRate = 30;

    Transform[] _shapes;
    Vector3[] _basePositions;
    Vector3[] _spinAxes;

    void Awake()
    {
        // Teams sends at most 30 fps; rendering more only heats up the GPU during the call.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate;
    }

    void Start()
    {
        if (ring == null) return;
        var count = ring.childCount;
        _shapes = new Transform[count];
        _basePositions = new Vector3[count];
        _spinAxes = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            _shapes[i] = ring.GetChild(i);
            _basePositions[i] = _shapes[i].localPosition;
            _spinAxes[i] = Random.onUnitSphere;
        }
    }

    void Update()
    {
        if (ring == null || _shapes == null) return;
        var t = Time.time;
        ring.Rotate(0f, ringDegreesPerSecond * Time.deltaTime, 0f, Space.World);
        for (var i = 0; i < _shapes.Length; i++)
        {
            var phase = i * 0.9f;
            _shapes[i].localPosition = _basePositions[i] + Vector3.up * (Mathf.Sin(t * bobSpeed + phase) * bobHeight);
            _shapes[i].Rotate(_spinAxes[i], spinDegreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
