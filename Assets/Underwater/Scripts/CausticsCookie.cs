using UnityEngine;
using UnityEngine.Rendering.Universal;

// Drifts the directional light's cookie so the caustic pattern crawls slowly over the sand,
// rocks and kelp, with a slow wobble so it doesn't look like a conveyor belt. Swapping the
// caustics texture is just the Light's cookie; this script stays.
[RequireComponent(typeof(Light))]
public class CausticsCookie : MonoBehaviour
{
    [SerializeField] Vector2 driftSpeed = new(0.25f, 0.12f);   // metres per second
    [SerializeField] float wobble = 0.6f;
    [SerializeField] float wobblePeriod = 13f;

    UniversalAdditionalLightData _data;
    Vector2 _baseOffset;

    void Start()
    {
        _data = GetComponent<UniversalAdditionalLightData>();
        if (_data != null) _baseOffset = _data.lightCookieOffset;
    }

    void Update()
    {
        if (_data == null) return;
        var t = Time.time;
        var w = t * Mathf.PI * 2f / wobblePeriod;
        var offset = _baseOffset + driftSpeed * t + new Vector2(Mathf.Sin(w), Mathf.Cos(w * 0.77f)) * wobble;
        // The cookie tiles, so wrapping by its size is seamless and keeps floats small in long calls.
        var size = _data.lightCookieSize;
        _data.lightCookieOffset = new Vector2(Mathf.Repeat(offset.x, size.x), Mathf.Repeat(offset.y, size.y));
    }
}
