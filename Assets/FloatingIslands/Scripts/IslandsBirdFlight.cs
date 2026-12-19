using UnityEngine;

// Every so often a small flock of gulls crosses the upper sky, left to right or right to
// left, along a gentle curve, then waits off-screen. Each gull flies on its own: it faces
// where it is going, banks into the turns of the curve, drifts a little within the flock,
// and flaps at its own rate and phase. The shoulders drive the stroke and the wingtips
// follow a little later (so the wing bends on the upstroke); now and then a gull stops
// flapping and glides with its wings held in a shallow M, the body bobbing with each beat.
// Each bird is a transform whose +z is its flight direction, with the model somewhere below
// it; the model has shoulder pivots Wing_A / Wing_B (flapping about the body's long axis)
// with wrist pivots Tip_A / Tip_B under them.
public class IslandsBirdFlight : MonoBehaviour
{
    [SerializeField] Transform[] birds;

    [Header("Wings")]
    [SerializeField] Vector2 flapRate = new(1.5f, 2.0f);   // beats per second, per bird
    [SerializeField] float flapAngle = 34f;
    [SerializeField] float dihedral = 8f;
    [SerializeField] float tipAngle = 28f;
    [SerializeField] float tipLag = 1.0f;                   // radians behind the shoulder
    [SerializeField] float glideDihedral = 10f;
    [SerializeField] float glideTipDroop = -12f;
    [SerializeField] Vector2 flapBurst = new(1.5f, 4f);     // seconds of flapping
    [SerializeField] Vector2 glideBurst = new(1.2f, 3.5f);  // seconds of gliding
    [SerializeField] float bob = 0.08f;                     // body rise and fall per beat, in metres

    [Header("Path")]
    [SerializeField] Vector2 intervalRange = new(25f, 50f);
    [SerializeField] float firstDelay = 4f;
    [SerializeField] float duration = 22f;
    [SerializeField] float halfSpan = 60f;
    [SerializeField] Vector2 heightRange = new(13f, 21f);
    [SerializeField] float rise = 3f;
    [SerializeField] float depthSwing = 14f;               // how far the curve bends towards / away from the camera
    [SerializeField] float wander = 0.9f;                  // how much each bird drifts within the flock
    [SerializeField] float bankPerTurn = 0.9f;             // degrees of roll per degree/second of turning
    [SerializeField] float maxBank = 35f;

    class Bird
    {
        public Transform Root, ShoulderL, ShoulderR, TipL, TipR;
        public Vector3 Offset;
        public float Phase, Rate, Strength, NextSwitch, Roll, Seed;
        public bool Flapping;
        public Vector3 Heading;
    }

    Bird[] _birds;
    float _nextLaunch;
    float _launchTime = -1f;
    float _direction = 1f;
    float _height;
    float _curvePhase;
    float _curveTurns;

    void Start()
    {
        _birds = new Bird[birds.Length];
        for (var i = 0; i < birds.Length; i++)
        {
            var root = birds[i];
            var b = new Bird
            {
                Root = root,
                Offset = root.localPosition,
                Phase = Random.value * Mathf.PI * 2f,
                Rate = Random.Range(flapRate.x, flapRate.y),
                Seed = Random.value * 100f,
                Flapping = true,
                Strength = 1f,
            };
            var wingA = Find(root, "Wing_A");
            var wingB = Find(root, "Wing_B");
            var aIsLeft = wingA != null && wingB != null && wingA.localPosition.x < wingB.localPosition.x;
            b.ShoulderL = aIsLeft ? wingA : wingB;
            b.ShoulderR = aIsLeft ? wingB : wingA;
            b.TipL = Find(b.ShoulderL, aIsLeft ? "Tip_A" : "Tip_B");
            b.TipR = Find(b.ShoulderR, aIsLeft ? "Tip_B" : "Tip_A");
            b.NextSwitch = Time.time + Random.Range(flapBurst.x, flapBurst.y);
            _birds[i] = b;
        }
        _nextLaunch = Time.time + firstDelay;
        Park();
    }

    static Transform Find(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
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
            _curvePhase = Random.Range(0f, Mathf.PI * 2f);
            _curveTurns = Random.Range(0.6f, 1.1f);
            foreach (var b in _birds)
            {
                b.Root.gameObject.SetActive(true);
                b.Heading = Vector3.zero;
                b.Roll = 0f;
            }
        }

        if (t - _launchTime >= duration + 4f)
        {
            _launchTime = -1f;
            _nextLaunch = t + Random.Range(intervalRange.x, intervalRange.y);
            Park();
            return;
        }

        var dt = Mathf.Max(Time.deltaTime, 1e-4f);
        foreach (var b in _birds)
        {
            var p = BirdPosition(b, t);
            var ahead = BirdPosition(b, t + 0.1f);
            var velocity = (ahead - p) / 0.1f;

            // Heading and bank: roll into the turn, in proportion to how fast it turns.
            var heading = velocity.normalized;
            var flat = new Vector3(heading.x, 0f, heading.z);
            if (b.Heading == Vector3.zero) b.Heading = flat;
            var turnRate = Vector3.SignedAngle(b.Heading, flat, Vector3.up) / dt;
            b.Heading = flat;
            var targetRoll = Mathf.Clamp(-turnRate * bankPerTurn, -maxBank, maxBank);
            b.Roll = Mathf.Lerp(b.Roll, targetRoll, 1f - Mathf.Exp(-dt * 2f));

            Flap(b, t, dt);
            var lift = -Mathf.Sin(b.Phase) * bob * b.Strength;
            b.Root.localPosition = p + Vector3.up * lift;
            b.Root.localRotation = Quaternion.LookRotation(heading, Vector3.up) * Quaternion.Euler(0f, 0f, b.Roll);
        }
    }

    // The flock follows one curve across the sky; each bird trails or leads it by its own
    // offset, which wanders slowly so the formation never looks rigid.
    Vector3 BirdPosition(Bird b, float t)
    {
        var s = b.Seed;
        var o = b.Offset + new Vector3(
            Mathf.Sin(t * 0.21f + s) * wander * 1.5f,
            Mathf.Sin(t * 0.33f + s * 1.7f) * wander,
            Mathf.Sin(t * 0.17f + s * 2.3f) * wander * 2f);
        var k = (t - _launchTime) / duration + o.x * _direction / (2f * halfSpan);
        var x = Mathf.LerpUnclamped(-halfSpan, halfSpan, k) * _direction;
        var y = _height + Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI) * rise + o.y;
        var z = Mathf.Sin(k * Mathf.PI * _curveTurns + _curvePhase) * depthSwing + o.z;
        return new Vector3(x, y, z);
    }

    void Flap(Bird b, float t, float dt)
    {
        if (t >= b.NextSwitch)
        {
            b.Flapping = !b.Flapping;
            var range = b.Flapping ? flapBurst : glideBurst;
            b.NextSwitch = t + Random.Range(range.x, range.y);
        }
        // Ease in and out of the glide; the stroke slows down as it fades.
        b.Strength = Mathf.MoveTowards(b.Strength, b.Flapping ? 1f : 0f, dt * 1.5f);
        b.Phase += dt * b.Rate * Mathf.PI * 2f * Mathf.Lerp(0.5f, 1f, b.Strength);

        var s = b.Strength;
        var shoulder = Mathf.Lerp(glideDihedral, dihedral + Mathf.Sin(b.Phase) * flapAngle, s);
        var tip = Mathf.Lerp(glideTipDroop, Mathf.Sin(b.Phase - tipLag) * tipAngle, s);
        // +angle about the body's long axis raises a wing on +x; mirror it for the left one.
        if (b.ShoulderL != null) b.ShoulderL.localRotation = Quaternion.Euler(0f, 0f, -shoulder);
        if (b.ShoulderR != null) b.ShoulderR.localRotation = Quaternion.Euler(0f, 0f, shoulder);
        if (b.TipL != null) b.TipL.localRotation = Quaternion.Euler(0f, 0f, -tip);
        if (b.TipR != null) b.TipR.localRotation = Quaternion.Euler(0f, 0f, tip);
    }

    void Park()
    {
        if (_birds == null) return;
        foreach (var b in _birds) b.Root.gameObject.SetActive(false);
    }
}
