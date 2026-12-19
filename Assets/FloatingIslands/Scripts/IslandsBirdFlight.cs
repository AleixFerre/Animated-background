using UnityEngine;

// Every so often a small flock crosses the upper sky, left to right or right to left, then
// waits off-screen. The slot moves as a whole and is mirrored on x to face the way it flies
// (a real side-view bird model facing +x turns around for free). `wings` are optional
// pivots (left, right, left, right...) that flap; leave it empty for an animated model.
public class IslandsBirdFlight : MonoBehaviour
{
    [SerializeField] Transform[] wings;
    [SerializeField] float flapSpeed = 7f;
    [SerializeField] float flapAngle = 30f;
    [SerializeField] float dihedral = 12f;
    [SerializeField] Vector2 intervalRange = new(25f, 50f);
    [SerializeField] float firstDelay = 4f;
    [SerializeField] float duration = 22f;
    [SerializeField] float halfSpan = 60f;
    [SerializeField] Vector2 heightRange = new(13f, 21f);
    [SerializeField] float rise = 3f;

    float _nextLaunch;
    float _launchTime = -1f;
    float _direction = 1f;
    float _height;
    float _depth;

    void Start()
    {
        _depth = transform.localPosition.z;
        _nextLaunch = Time.time + firstDelay;
        Park();
    }

    void Update()
    {
        var t = Time.time;
        if (_launchTime < 0f)
        {
            if (t < _nextLaunch) return;
            _launchTime = t;
            _direction = Random.value < 0.5f ? -1f : 1f;
            _height = Random.Range(heightRange.x, heightRange.y);
            transform.localScale = new Vector3(_direction, 1f, 1f);
        }

        var k = (t - _launchTime) / duration;
        if (k >= 1f)
        {
            _launchTime = -1f;
            _nextLaunch = t + Random.Range(intervalRange.x, intervalRange.y);
            Park();
            return;
        }

        var x = Mathf.Lerp(-halfSpan, halfSpan, k) * _direction;
        var y = _height + Mathf.Sin(k * Mathf.PI) * rise;
        transform.localPosition = new Vector3(x, y, _depth);
        Flap(t);
    }

    // Flapping fades in and out slowly, so the flock alternates flapping and gliding.
    void Flap(float t)
    {
        if (wings == null) return;
        var strength = Mathf.Clamp01(0.6f + 0.6f * Mathf.Sin(t * 0.9f));
        for (var i = 0; i < wings.Length; i++)
        {
            if (wings[i] == null) continue;
            var bird = i / 2;
            var angle = dihedral + Mathf.Sin(t * flapSpeed + bird * 1.7f) * flapAngle * strength;
            wings[i].localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0) ? -angle : angle);
        }
    }

    void Park() => transform.localPosition = new Vector3(halfSpan * 2f, heightRange.y, _depth);
}
