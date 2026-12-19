using UnityEngine;

// Gentle jellyfish motion: a slow bob and wander around where it was placed, a slight
// tilt, and a small lift on every pulse of the bell. `bell` is optional: the placeholder
// squashes it to fake the pulse; the real model's own animation should do that instead
// (leave it empty and match pulsePeriod to the clip).
public class JellyfishDrift : MonoBehaviour
{
    [SerializeField] Transform bell;
    [SerializeField] float pulsePeriod = 3.2f;
    [SerializeField] float pulseLift = 0.12f;
    [SerializeField] float pulseSquash = 0.12f;
    [SerializeField] float bobAmplitude = 0.35f;
    [SerializeField] float bobPeriod = 11f;
    [SerializeField] float wanderAmplitude = 0.5f;
    [SerializeField] float wanderPeriod = 37f;
    [SerializeField] float tiltDegrees = 6f;

    Vector3 _home;
    Quaternion _homeRotation;
    Vector3 _bellScale;

    void Start()
    {
        _home = transform.localPosition;
        _homeRotation = transform.localRotation;
        if (bell != null) _bellScale = bell.localScale;
    }

    void Update()
    {
        var t = Time.time;
        // Pulse: quick contraction in the first part of the cycle, slow relax after it.
        var cycle = Mathf.Repeat(t / pulsePeriod, 1f);
        var contraction = cycle < 0.25f ? Mathf.Sin(cycle / 0.25f * Mathf.PI) : 0f;
        // Lift accumulates during the contraction and sinks back slowly over the cycle.
        var lift = (cycle < 0.25f ? Mathf.SmoothStep(0f, 1f, cycle / 0.25f) : 1f - Mathf.SmoothStep(0f, 1f, (cycle - 0.25f) / 0.75f)) * pulseLift;

        var bob = Mathf.Sin(t * Mathf.PI * 2f / bobPeriod) * bobAmplitude;
        var wander = Mathf.Sin(t * Mathf.PI * 2f / wanderPeriod + 0.7f) * wanderAmplitude;
        transform.localPosition = _home + new Vector3(wander, bob + lift, wander * 0.4f);

        var tilt = Mathf.Sin(t * Mathf.PI * 2f / (bobPeriod * 1.3f) + 1.9f) * tiltDegrees;
        transform.localRotation = _homeRotation * Quaternion.Euler(tilt * 0.5f, 0f, tilt);

        if (bell != null)
        {
            var s = contraction * pulseSquash;
            bell.localScale = Vector3.Scale(_bellScale, new Vector3(1f - s, 1f + s * 0.8f, 1f - s));
        }
    }
}
