using UnityEngine;

// Sways a chain of joints (each one a child of the previous) like kelp in a slow current.
// Every joint bends a little, a bit later than the one below it, so a wave travels up the
// stalk and the tip moves the most. The chain is the placeholder's segments now; with a
// rigged kelp model assign its bones instead. A kelp that sways in its shader doesn't need this.
public class KelpSway : MonoBehaviour
{
    [SerializeField] Transform[] joints;
    [SerializeField] float bendDegrees = 3.5f;        // per joint
    [SerializeField] float period = 7f;
    [SerializeField] float lagPerJoint = 0.35f;       // radians
    [SerializeField, Range(0f, 1f)] float depthSway = 0.4f;
    [SerializeField] float seed;

    Quaternion[] _rest;

    void Start()
    {
        _rest = new Quaternion[joints.Length];
        for (var i = 0; i < joints.Length; i++)
            if (joints[i] != null) _rest[i] = joints[i].localRotation;
    }

    void Update()
    {
        var t = Time.time * Mathf.PI * 2f / period + seed;
        for (var i = 0; i < joints.Length; i++)
        {
            if (joints[i] == null) continue;
            var a = t - i * lagPerJoint;
            // Two unrelated sines so the sway never looks like a metronome.
            var side = Mathf.Sin(a) + 0.35f * Mathf.Sin(a * 1.73f + 1.1f);
            var depth = Mathf.Sin(a * 0.61f + 2.3f) * depthSway;
            joints[i].localRotation = _rest[i] * Quaternion.Euler(depth * bendDegrees, 0f, side * bendDegrees);
        }
    }
}
