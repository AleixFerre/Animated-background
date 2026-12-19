using UnityEngine;

// Very slow look-around so the layers (mountains, aurora, stars) shift against each other.
// Periods are long and unrelated so the motion never visibly repeats during a call.
public class CameraDrift : MonoBehaviour
{
    [SerializeField] float yawAmplitude = 1.5f;
    [SerializeField] float yawPeriod = 70f;
    [SerializeField] float pitchAmplitude = 0.4f;
    [SerializeField] float pitchPeriod = 53f;

    Quaternion _baseRotation;

    void Start() => _baseRotation = transform.localRotation;

    void LateUpdate()
    {
        var t = Time.time;
        var yaw = Mathf.Sin(t * Mathf.PI * 2f / yawPeriod) * yawAmplitude;
        var pitch = Mathf.Sin(t * Mathf.PI * 2f / pitchPeriod + 1.3f) * pitchAmplitude;
        transform.localRotation = _baseRotation * Quaternion.Euler(pitch, yaw, 0f);
    }
}
