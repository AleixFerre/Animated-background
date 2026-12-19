using UnityEngine;

// Jellyfish swimming: a pulse cycle (quick contraction of the bell, slow relaxation, short
// rest) where each contraction pushes the body along its own up axis and it sinks slowly
// between pulses, held near where it was placed by a weak spring; plus a slow wander and
// tilt. Contraction (0..1) is read by JellyfishBell (bell shape) and JellyfishTentacles
// (rim anchors), which run after this in the same frame.
[DefaultExecutionOrder(-10)]
public class JellyfishDrift : MonoBehaviour
{
    [Header("Pulse")]
    [SerializeField] float pulsePeriod = 3.4f;
    [SerializeField, Range(0.05f, 0.5f)] float contractFraction = 0.2f;   // of the cycle
    [SerializeField, Range(0.1f, 0.9f)] float relaxFraction = 0.5f;
    [SerializeField] float thrust = 0.75f;          // m/s gained over one full contraction
    [SerializeField] float sinkAcceleration = 0.2f; // m/s² pulling down between pulses
    [SerializeField] float drag = 1.6f;             // 1/s
    [SerializeField] float homeSpring = 0.25f;      // 1/s², keeps it around its start point

    [Header("Wander")]
    [SerializeField] float wanderAmplitude = 0.5f;
    [SerializeField] float wanderPeriod = 37f;
    [SerializeField] float tiltDegrees = 7f;
    [SerializeField] float tiltPeriod = 14f;

    public float Contraction { get; private set; }

    Vector3 _home;
    Quaternion _homeRotation;
    Vector3 _offset;     // swim displacement from home (world-aligned, metres)
    Vector3 _velocity;
    float _phase;

    void Start()
    {
        _home = transform.localPosition;
        _homeRotation = transform.localRotation;
        _phase = Random.value * 0.5f;
    }

    void Update()
    {
        var dt = Mathf.Min(Time.deltaTime, 0.1f);
        var t = Time.time;

        _phase = Mathf.Repeat(_phase + dt / pulsePeriod, 1f);
        var previous = Contraction;
        Contraction = PulseShape(_phase);

        var tilt = Mathf.Sin(t * Mathf.PI * 2f / tiltPeriod + 1.9f) * tiltDegrees;
        var tiltZ = Mathf.Sin(t * Mathf.PI * 2f / (tiltPeriod * 1.37f)) * tiltDegrees * 0.6f;
        var rotation = _homeRotation * Quaternion.Euler(tiltZ, 0f, tilt);
        var up = rotation * Vector3.up;

        // Thrust only while the bell closes; sink, drag and the home spring the rest of the time.
        var closing = Mathf.Max(0f, Contraction - previous);
        _velocity += up * (thrust * closing);
        _velocity += (Vector3.down * sinkAcceleration - _offset * homeSpring) * dt;
        _velocity *= Mathf.Exp(-drag * dt);
        _offset += _velocity * dt;

        var wander = Mathf.Sin(t * Mathf.PI * 2f / wanderPeriod + 0.7f) * wanderAmplitude;
        var wanderZ = Mathf.Sin(t * Mathf.PI * 2f / (wanderPeriod * 1.61f) + 2.2f) * wanderAmplitude * 0.4f;
        transform.localPosition = _home + _offset + new Vector3(wander, 0f, wanderZ);
        transform.localRotation = rotation;
    }

    // 0 = relaxed, 1 = fully contracted: fast ease-in close, slower ease-out open, then rest.
    float PulseShape(float p)
    {
        if (p < contractFraction) return Mathf.SmoothStep(0f, 1f, p / contractFraction);
        var r = (p - contractFraction) / relaxFraction;
        return r < 1f ? 1f - Mathf.SmoothStep(0f, 1f, r) : 0f;
    }
}
