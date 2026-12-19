using UnityEngine;

// Gentle sway for foliage: rotates around the object's own pivot with two unrelated sine
// waves, so the motion never looks mechanical or visibly repeats. Put the pivot where the
// thing is anchored (for the plant, the top of the pot) and keep angles small: the video
// encoder smears anything that moves fast.
public class CozySway : MonoBehaviour
{
    [SerializeField] float angle = 2.5f;      // degrees, side to side (local Z)
    [SerializeField] float period = 6.5f;
    [SerializeField] float nodAngle = 1.2f;   // degrees, toward / away from the camera (local X)
    [SerializeField] float nodPeriod = 9.7f;
    [SerializeField] float phase;

    Quaternion _baseRotation;

    void Start() => _baseRotation = transform.localRotation;

    void Update()
    {
        var t = Time.time + phase;
        var side = Mathf.Sin(t * Mathf.PI * 2f / period) * angle;
        var nod = Mathf.Sin(t * Mathf.PI * 2f / nodPeriod + 0.7f) * nodAngle;
        transform.localRotation = _baseRotation * Quaternion.Euler(nod, 0f, side);
    }
}
