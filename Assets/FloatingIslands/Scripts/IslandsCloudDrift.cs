using UnityEngine;

// Moves a cloud sideways at a constant speed and wraps it around once it has fully left
// the frame (halfSpan is measured from wrapCenter along local x). Optional slow sway on
// top; the big foreground clouds use only the sway so they stay framed in their corners.
public class IslandsCloudDrift : MonoBehaviour
{
    [SerializeField] float speed = 2f;
    [SerializeField] float halfSpan = 300f;
    [SerializeField] float wrapCenter;
    [SerializeField] float swayAmplitude;
    [SerializeField] float swayPeriod = 40f;
    [SerializeField] float phase;

    Vector3 _basePosition;

    void Start() => _basePosition = transform.localPosition;

    void Update()
    {
        var t = Time.time;
        var x = _basePosition.x;
        if (speed != 0f)
            x = wrapCenter - halfSpan + Mathf.Repeat(x - wrapCenter + halfSpan + speed * t, halfSpan * 2f);

        var a = t * Mathf.PI * 2f / swayPeriod + phase;
        x += Mathf.Sin(a) * swayAmplitude;
        var y = _basePosition.y + Mathf.Sin(a * 0.6f + 0.8f) * swayAmplitude * 0.3f;
        transform.localPosition = new Vector3(x, y, _basePosition.z);
    }
}
