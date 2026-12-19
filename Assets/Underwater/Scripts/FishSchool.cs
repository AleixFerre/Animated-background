using UnityEngine;

// Every so often, swims a school of fish across the frame along the slot's local X axis
// (positive or negative), then hides it and waits. Each fish keeps the offset it was
// placed at under fishRoot and adds its own slow drift and a tail-beat wiggle, so the
// school breathes instead of moving as one rigid block. Works with any child objects; the
// fish face their local +Z. Fish with a legacy Animation (the swim clip) get a random phase
// and speed every time the school appears, so their tails don't beat in sync.
public class FishSchool : MonoBehaviour
{
    [SerializeField] Transform fishRoot;

    [Header("Path")]
    [SerializeField] float direction = 1f;          // +1 swims towards +X, -1 towards -X
    [SerializeField] float pathLength = 30f;        // centred on the slot, should start and end off screen
    [SerializeField] Vector2 speedRange = new(1.4f, 1.9f);
    [SerializeField] Vector2 heightJitter = new(-0.6f, 0.6f);
    [SerializeField] float meanderAmplitude = 0.4f;
    [SerializeField] float meanderPeriod = 9f;

    [Header("Timing")]
    [SerializeField] float firstDelay = 2f;
    [SerializeField] Vector2 intervalRange = new(12f, 25f);

    [Header("Individual motion")]
    [SerializeField] float driftAmplitude = 0.25f;
    [SerializeField] float driftPeriod = 5f;
    [SerializeField] float wiggleDegrees = 7f;
    [SerializeField] float wiggleFrequency = 2.2f;   // Hz; the real models' swim animation can replace this (set 0)
    [SerializeField] int seed = 1;

    Transform[] _fish;
    Vector3[] _offsets;
    float[] _phase;
    Quaternion _facing;
    float _start = -1f;
    float _nextStart;
    float _speed;
    float _height;

    void Start()
    {
        var random = new System.Random(seed);
        var count = fishRoot != null ? fishRoot.childCount : 0;
        _fish = new Transform[count];
        _offsets = new Vector3[count];
        _phase = new float[count];
        for (var i = 0; i < count; i++)
        {
            _fish[i] = fishRoot.GetChild(i);
            _offsets[i] = _fish[i].localPosition;
            _phase[i] = (float)random.NextDouble() * Mathf.PI * 2f;
        }
        _facing = Quaternion.LookRotation(new Vector3(Mathf.Sign(direction), 0f, 0f));
        _nextStart = Time.time + firstDelay;
        if (fishRoot != null) fishRoot.gameObject.SetActive(false);
    }

    void DesyncSwimClips()
    {
        foreach (var anim in fishRoot.GetComponentsInChildren<Animation>())
        foreach (AnimationState state in anim)
        {
            state.time = Random.value * state.length;
            state.speed = Random.Range(0.8f, 1.25f);
        }
    }

    void Update()
    {
        if (fishRoot == null) return;
        var t = Time.time;

        if (_start < 0f)
        {
            if (t < _nextStart) return;
            _start = t;
            _speed = Random.Range(speedRange.x, speedRange.y);
            _height = Random.Range(heightJitter.x, heightJitter.y);
            fishRoot.gameObject.SetActive(true);
            DesyncSwimClips();
        }

        var travelled = (t - _start) * _speed;
        if (travelled > pathLength)
        {
            fishRoot.gameObject.SetActive(false);
            _start = -1f;
            _nextStart = t + Random.Range(intervalRange.x, intervalRange.y);
            return;
        }

        var sign = Mathf.Sign(direction);
        var meander = Mathf.Sin(t * Mathf.PI * 2f / meanderPeriod) * meanderAmplitude;
        fishRoot.localPosition = new Vector3(sign * (travelled - pathLength * 0.5f), _height + meander, 0f);

        var driftSpeed = Mathf.PI * 2f / driftPeriod;
        var wiggleSpeed = Mathf.PI * 2f * wiggleFrequency;
        for (var i = 0; i < _fish.Length; i++)
        {
            var p = _phase[i];
            var drift = new Vector3(
                Mathf.Sin(t * driftSpeed * 0.7f + p) * driftAmplitude,
                Mathf.Sin(t * driftSpeed + p * 1.3f) * driftAmplitude * 0.6f,
                Mathf.Sin(t * driftSpeed * 0.5f + p * 2.1f) * driftAmplitude);
            _fish[i].localPosition = _offsets[i] + drift;
            var wiggle = Mathf.Sin(t * wiggleSpeed + p) * wiggleDegrees;
            _fish[i].localRotation = _facing * Quaternion.Euler(0f, wiggle, 0f);
        }
    }
}
