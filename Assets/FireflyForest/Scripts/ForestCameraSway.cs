using UnityEngine;

// Slow sideways sway of the camera rig. Unlike CameraDrift (rotation only), moving the
// camera is what makes near trunks slide past the far treeline: that parallax is what
// sells the depth of the layered forest. Periods are long and unrelated so it never
// visibly loops; amplitudes stay small so the trunks never leave the frame edges.
public class ForestCameraSway : MonoBehaviour
{
    [SerializeField] Vector3 amplitude = new(0.55f, 0.1f, 0.3f);
    [SerializeField] Vector3 period = new(47f, 31f, 61f);

    Vector3 _basePosition;

    void Start() => _basePosition = transform.localPosition;

    void LateUpdate()
    {
        var t = Time.time * Mathf.PI * 2f;
        transform.localPosition = _basePosition + new Vector3(
            Mathf.Sin(t / period.x) * amplitude.x,
            Mathf.Sin(t / period.y + 0.7f) * amplitude.y,
            Mathf.Sin(t / period.z + 2.1f) * amplitude.z);
    }
}
