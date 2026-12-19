using UnityEngine;

// A faint whale swimming slowly through the distant sky, along local x: `travel` metres,
// then it starts again (it fades in at the start and out at the end, as if through haze).
//
// The swim is procedural and everything hangs off one stroke phase, so the body and the
// movement always agree:
// - the phase advances with the distance actually travelled (`strideLength` metres per
//   stroke), so the strokes speed up and slow down with the whale;
// - a wave runs down the spine to the flukes (up and down, as whales swim), growing
//   towards the tail;
// - each half stroke pushes: the speed surges a little just after the fluke's fastest
//   sweep, the body heaves against the fluke and pitches and banks slightly with it;
// - the long pectoral flippers only drift a few degrees, lagging behind the body.
// Fading writes _BaseColor alpha through a property block, so the material stays shared.
public class IslandsWhaleGlide : MonoBehaviour
{
    [SerializeField] Renderer[] renderers;
    [Tooltip("Spine bones from the head back to the flukes.")]
    [SerializeField] Transform[] spine;
    [SerializeField] Transform head;
    [Tooltip("Left/right flipper bones, shoulder first.")]
    [SerializeField] Transform[] flipperLeft;
    [SerializeField] Transform[] flipperRight;

    [Header("Path")]
    [SerializeField] float travel = 200f;
    [SerializeField] float cruiseSpeed = 1.6f;
    [SerializeField, Range(0f, 1f)] float startFraction = 0.4f;
    [SerializeField, Range(0.01f, 0.5f)] float fadeFraction = 0.2f;
    [SerializeField] float driftHeight = 1.5f;
    [SerializeField] float driftPeriod = 40f;

    [Header("Stroke")]
    [SerializeField] float strideLength = 12f;
    [Tooltip("Degrees per spine bone, head end first; the last one is the flukes.")]
    [SerializeField] float[] spineDegrees = { 1.5f, 3f, 6f, 12f };
    [SerializeField] float waveLag = 0.55f;
    [SerializeField] float headDegrees = 1.5f;
    [SerializeField, Range(0f, 0.5f)] float surge = 0.22f;
    [SerializeField] float heave = 0.9f;
    [SerializeField] float pitchDegrees = 2.2f;
    [SerializeField] float bankDegrees = 1.2f;
    [SerializeField] float flipperDegrees = 5f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Vector3 _basePosition;
    Quaternion _baseRotation;
    Color[] _baseColors;
    MaterialPropertyBlock _block;

    float _distance;
    float _phase;

    Quaternion[] _spineBind;
    Vector3[] _spineAxis;
    Quaternion _headBind;
    Vector3 _headAxis;
    Quaternion[] _leftBind, _rightBind;
    Vector3[] _leftAxis, _rightAxis;

    void Start()
    {
        _basePosition = transform.localPosition;
        _baseRotation = transform.localRotation;
        _block = new MaterialPropertyBlock();
        _baseColors = new Color[renderers.Length];
        for (var i = 0; i < renderers.Length; i++)
        {
            var material = renderers[i] != null ? renderers[i].sharedMaterial : null;
            _baseColors[i] = material != null && material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
        }
        _distance = startFraction * travel;
        SetUpRig();
    }

    // Rotation axes, measured once in the rest pose and kept in each bone's parent space, are
    // signed so that a positive angle lifts the part behind the joint (tail up, flipper up).
    void SetUpRig()
    {
        if (spine == null || spine.Length == 0 || head == null) return;
        var tail = spine[spine.Length - 1];
        var forward = (head.position - tail.position).normalized;
        var side = flipperLeft.Length > 0 && flipperRight.Length > 0
            ? (flipperLeft[0].position - flipperRight[0].position).normalized
            : Vector3.Cross(Vector3.up, forward).normalized;
        side = Vector3.ProjectOnPlane(side, forward).normalized;
        var up = Vector3.Cross(forward, side).normalized;
        if (up.y < 0f) up = -up;

        // Rotating by +a about `axis` moves a point behind the joint (at -forward) along
        // a x (-forward); flip the axis so that is +up.
        var bend = Vector3.Dot(Vector3.Cross(side, -forward), up) > 0f ? side : -side;

        _spineBind = new Quaternion[spine.Length];
        _spineAxis = new Vector3[spine.Length];
        for (var i = 0; i < spine.Length; i++)
        {
            _spineBind[i] = spine[i].localRotation;
            _spineAxis[i] = spine[i].parent.InverseTransformDirection(bend);
        }
        _headBind = head.localRotation;
        // The head sits in front of its joint: the same axis lifts it when negated.
        _headAxis = head.parent.InverseTransformDirection(-bend);

        Flippers(flipperLeft, side, forward, up, out _leftBind, out _leftAxis);
        Flippers(flipperRight, -side, forward, up, out _rightBind, out _rightAxis);
    }

    static void Flippers(Transform[] bones, Vector3 outward, Vector3 forward, Vector3 up, out Quaternion[] bind, out Vector3[] axis)
    {
        bind = new Quaternion[bones.Length];
        axis = new Vector3[bones.Length];
        var lift = Vector3.Dot(Vector3.Cross(forward, outward), up) > 0f ? forward : -forward;
        for (var i = 0; i < bones.Length; i++)
        {
            bind[i] = bones[i].localRotation;
            axis[i] = bones[i].parent.InverseTransformDirection(lift);
        }
    }

    void Update()
    {
        var dt = Mathf.Min(Time.deltaTime, 0.1f);
        // Thrust peaks when the flukes sweep fastest (twice per stroke); the body's speed
        // follows a little later.
        var fluke = _phase - waveLag * (spine.Length - 1);
        var speed = cruiseSpeed * (1f + surge * Mathf.Cos(2f * (fluke - 0.5f)));
        var step = speed * dt;
        _distance += step;
        _phase += step / strideLength * Mathf.PI * 2f;
        if (_distance >= travel) _distance -= travel;
        if (_phase > 1000f) _phase -= Mathf.PI * 2f * 100f;

        Swim(fluke);

        var k = _distance / travel;
        var tailUp = Mathf.Sin(fluke);
        // The body rides against the flukes: up as they sweep down, nose down as they lift.
        var drift = Mathf.Sin(Time.time * Mathf.PI * 2f / driftPeriod) * driftHeight;
        transform.localPosition = _basePosition + new Vector3(k * travel, drift - tailUp * heave, 0f);
        var pitch = -Mathf.Sin(_phase - waveLag) * pitchDegrees;
        var bank = Mathf.Sin(_phase * 0.5f + 0.7f) * bankDegrees;
        transform.localRotation = _baseRotation * Quaternion.Euler(bank, 0f, pitch);

        var fade = Mathf.SmoothStep(0f, 1f, k / fadeFraction) * Mathf.SmoothStep(0f, 1f, (1f - k) / fadeFraction);
        for (var i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            var color = _baseColors[i];
            color.a *= fade;
            renderers[i].GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, color);
            renderers[i].SetPropertyBlock(_block);
        }
    }

    void Swim(float fluke)
    {
        if (_spineBind == null) return;
        for (var i = 0; i < spine.Length; i++)
        {
            var degrees = i < spineDegrees.Length ? spineDegrees[i] : spineDegrees[spineDegrees.Length - 1];
            var angle = Mathf.Sin(_phase - waveLag * i) * degrees;
            spine[i].localRotation = Quaternion.AngleAxis(angle, _spineAxis[i]) * _spineBind[i];
        }
        head.localRotation = Quaternion.AngleAxis(-Mathf.Sin(_phase + waveLag) * headDegrees, _headAxis) * _headBind;

        // Flippers barely move: a slow lift that trails the body, more at the tip.
        for (var i = 0; i < flipperLeft.Length; i++)
        {
            var angle = Mathf.Sin(_phase - waveLag * (2 + i)) * flipperDegrees * (i == 0 ? 1f : 0.5f);
            flipperLeft[i].localRotation = Quaternion.AngleAxis(angle, _leftAxis[i]) * _leftBind[i];
        }
        for (var i = 0; i < flipperRight.Length; i++)
        {
            var angle = Mathf.Sin(_phase - waveLag * (2 + i)) * flipperDegrees * (i == 0 ? 1f : 0.5f);
            flipperRight[i].localRotation = Quaternion.AngleAxis(angle, _rightAxis[i]) * _rightBind[i];
        }
    }
}
