using UnityEngine;

// Slow float for a floating island. It sits on the island slot, so the real mesh, its trees
// and its waterfall all ride along. Each island gets its own period and phase so they
// never move in lockstep, and a tiny rock so they don't look like they're on a rail.
public class IslandBob : MonoBehaviour
{
    [SerializeField] float amplitude = 0.6f;
    [SerializeField] float period = 10f;
    [SerializeField] float phase;
    [SerializeField] float rockDegrees = 0.6f;

    Vector3 _basePosition;
    Quaternion _baseRotation;

    void Start()
    {
        _basePosition = transform.localPosition;
        _baseRotation = transform.localRotation;
    }

    void Update()
    {
        var a = Time.time * Mathf.PI * 2f / period + phase;
        transform.localPosition = _basePosition + Vector3.up * (Mathf.Sin(a) * amplitude);
        // Roll lags the bob by a quarter turn, like something hanging in a slow current.
        var roll = Mathf.Cos(a) * rockDegrees;
        var pitch = Mathf.Sin(a * 0.73f + 1.1f) * rockDegrees * 0.5f;
        transform.localRotation = _baseRotation * Quaternion.Euler(pitch, 0f, roll);
    }
}
