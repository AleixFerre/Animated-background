using UnityEngine;

// Flies the slot straight across the skyline along its lane, waits a few seconds and goes
// again. Each lane has one direction, so headlights (warm) and tail lights (red) keep to
// their own side of the traffic. The trail lives on the slot so it survives the swap to a
// real car model; only its material and the Placeholder head are stand-ins.
public class CityFlyingCar : MonoBehaviour
{
    [SerializeField] TrailRenderer trail;
    [SerializeField] float startX = -110f;
    [SerializeField] float endX = 110f;
    [SerializeField] Vector2 heightRange = new(28f, 33f);
    [SerializeField] Vector2 speedRange = new(17f, 24f);
    [SerializeField] Vector2 intervalRange = new(5f, 12f);
    [SerializeField] float firstDelay = 1f;
    [SerializeField] float bobAmplitude = 0.3f;
    [SerializeField] float bobPeriod = 3f;

    bool _flying;
    float _nextLaunch;
    float _x;
    float _height;
    float _speed;
    float _depth;

    void Start()
    {
        _depth = transform.localPosition.z;
        _nextLaunch = Time.time + firstDelay;
        Park();
    }

    void Update()
    {
        if (!_flying)
        {
            if (Time.time >= _nextLaunch) Launch();
            return;
        }

        _x = Mathf.MoveTowards(_x, endX, _speed * Time.deltaTime);
        // A slow bob so the car reads as hovering rather than sliding on a rail.
        var y = _height + Mathf.Sin(Time.time * Mathf.PI * 2f / bobPeriod) * bobAmplitude;
        transform.localPosition = new Vector3(_x, y, _depth);

        if (_x == endX)
        {
            _flying = false;
            _nextLaunch = Time.time + Random.Range(intervalRange.x, intervalRange.y);
            Park();
        }
    }

    void Launch()
    {
        _x = startX;
        _height = Random.Range(heightRange.x, heightRange.y);
        _speed = Random.Range(speedRange.x, speedRange.y);

        // Jump to the start off screen without drawing a line from where the last trip ended.
        if (trail != null) trail.emitting = false;
        transform.localPosition = new Vector3(_x, _height, _depth);
        if (trail != null)
        {
            trail.Clear();
            trail.emitting = true;
        }
        _flying = true;
    }

    // Waits off screen at the start of the lane; the old trail fades out on its own.
    void Park()
    {
        if (trail != null) trail.emitting = false;
        transform.localPosition = new Vector3(startX, heightRange.x, _depth);
    }
}
