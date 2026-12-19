using UnityEngine;

// Every so often, streaks a short trail across the sky dome and then waits again.
// Only the trail and head materials are placeholders.
public class ShootingStar : MonoBehaviour
{
    [SerializeField] TrailRenderer trail;
    [SerializeField] Transform head;
    [SerializeField] Vector2 intervalRange = new(20f, 40f);
    [SerializeField] float firstDelay = 6f;
    [SerializeField] float radius = 700f;
    [SerializeField] Vector2 elevationRange = new(18f, 32f);
    [SerializeField] Vector2 azimuthRange = new(-30f, 30f);
    [SerializeField] float travelDegrees = 14f;
    [SerializeField] float duration = 0.9f;
    [SerializeField] float headSize = 4f;

    float _nextLaunch;
    float _launchTime = -1f;
    Vector3 _from;
    Vector3 _to;

    void Start()
    {
        _nextLaunch = Time.time + firstDelay;
        Hide();
    }

    void Update()
    {
        if (_launchTime < 0f)
        {
            if (Time.time >= _nextLaunch) Launch();
            return;
        }

        var k = (Time.time - _launchTime) / duration;
        if (k >= 1f)
        {
            Hide();
            _launchTime = -1f;
            _nextLaunch = Time.time + Random.Range(intervalRange.x, intervalRange.y);
            return;
        }

        transform.localPosition = Vector3.Slerp(_from, _to, k) * radius;
        if (head != null) head.localScale = Vector3.one * (headSize * Mathf.Sin(k * Mathf.PI));
    }

    void Launch()
    {
        var azimuth = Random.Range(azimuthRange.x, azimuthRange.y);
        var elevation = Random.Range(elevationRange.x, elevationRange.y);
        var side = Random.value < 0.5f ? -1f : 1f;
        _from = Direction(azimuth, elevation);
        _to = Direction(azimuth + side * travelDegrees * 0.9f, elevation - travelDegrees * 0.45f);

        // Jump to the start without drawing a line from wherever the last streak ended.
        if (trail != null) trail.emitting = false;
        transform.localPosition = _from * radius;
        if (trail != null)
        {
            trail.Clear();
            trail.emitting = true;
        }
        if (head != null) head.gameObject.SetActive(true);
        _launchTime = Time.time;
    }

    void Hide()
    {
        if (trail != null) trail.emitting = false;
        if (head != null) head.gameObject.SetActive(false);
    }

    static Vector3 Direction(float azimuthDegrees, float elevationDegrees)
    {
        var az = azimuthDegrees * Mathf.Deg2Rad;
        var el = elevationDegrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az));
    }
}
