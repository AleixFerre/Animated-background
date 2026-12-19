using UnityEngine;

// Drives the firefly particles by hand: each firefly wanders around a fixed home point
// and blinks with a slow fade in / fade out, out of step with the others. Homes are
// picked once through the camera so most of them stay out of the area the person
// covers (bottom centre), where movement would fight the webcam cut-out and compress badly.
// Swapping the firefly sprite is a material change on the ParticleSystemRenderer.
[RequireComponent(typeof(ParticleSystem))]
public class ForestFireflies : MonoBehaviour
{
    [SerializeField] Camera view;
    [SerializeField] int count = 35;
    [SerializeField] Vector2 depthRange = new(9f, 34f);
    [SerializeField] Vector2 viewportYRange = new(0.12f, 0.62f);
    [SerializeField] float minHeight = 0.9f;  // keeps the glow card clear of the floor
    [SerializeField] Vector2 sizeRange = new(0.3f, 0.55f);

    [Header("Keep clear of the person")]
    [SerializeField] Vector2 avoidMin = new(0.3f, 0f);   // viewport, (0,0) = bottom left
    [SerializeField] Vector2 avoidMax = new(0.7f, 0.58f);
    [SerializeField, Range(0f, 1f)] float avoidChance = 0.93f;

    [Header("Motion")]
    [SerializeField] float wander = 0.7f;
    [SerializeField] Vector2 wanderSpeedRange = new(0.12f, 0.35f); // radians per second
    [SerializeField] Vector2 blinkPeriodRange = new(3.5f, 7.5f);
    [SerializeField, Range(0.1f, 0.9f)] float onFraction = 0.45f;
    [SerializeField, Range(0f, 1f)] float minGlow = 0.06f;
    [SerializeField] int seed = 17;

    ParticleSystem _system;
    ParticleSystem.Particle[] _particles;
    Vector3[] _home;
    Vector3[] _speed;
    Vector3[] _phase;
    float[] _period;
    float[] _blinkOffset;
    float[] _size;

    void Start()
    {
        _system = GetComponent<ParticleSystem>();
        if (view == null) view = Camera.main;
        var random = new System.Random(seed);
        float Next() => (float)random.NextDouble();
        float Range(Vector2 r) => Mathf.Lerp(r.x, r.y, Next());

        _particles = new ParticleSystem.Particle[count];
        _home = new Vector3[count];
        _speed = new Vector3[count];
        _phase = new Vector3[count];
        _period = new float[count];
        _blinkOffset = new float[count];
        _size = new float[count];

        for (var i = 0; i < count; i++)
        {
            _home[i] = PickHome(Next, Range);
            _speed[i] = new Vector3(Range(wanderSpeedRange), Range(wanderSpeedRange) * 0.8f, Range(wanderSpeedRange));
            _phase[i] = new Vector3(Next(), Next(), Next()) * Mathf.PI * 2f;
            _period[i] = Range(blinkPeriodRange);
            _blinkOffset[i] = Next();
            _size[i] = Range(sizeRange);
            _particles[i] = new ParticleSystem.Particle
            {
                position = _home[i],
                startSize = _size[i],
                startColor = new Color32(255, 255, 255, 0),
                startLifetime = 100000f,
                remainingLifetime = 100000f,
            };
        }

        _system.SetParticles(_particles, count);
        if (!_system.isPlaying) _system.Play();
    }

    // Random point in the camera view at a random depth; points inside the person's area
    // are usually re-rolled. Returned in this object's local space.
    Vector3 PickHome(System.Func<float> next, System.Func<Vector2, float> range)
    {
        var world = Vector3.zero;
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var vx = Mathf.Lerp(0.03f, 0.97f, next());
            var vy = range(viewportYRange);
            var inside = vx > avoidMin.x && vx < avoidMax.x && vy > avoidMin.y && vy < avoidMax.y;
            if (inside && next() < avoidChance) continue;
            world = view != null
                ? view.ViewportToWorldPoint(new Vector3(vx, vy, range(depthRange)))
                : new Vector3((vx - 0.5f) * 20f, vy * 5f, range(depthRange));
            if (world.y < minHeight) world.y = minHeight + next();
            break;
        }
        return transform.InverseTransformPoint(world);
    }

    void Update()
    {
        if (_particles == null) return;
        var t = Time.time;
        for (var i = 0; i < _particles.Length; i++)
        {
            var s = _speed[i];
            var p = _phase[i];
            // Two unrelated sines per axis: a lazy loop plus a small faster wobble.
            var offset = new Vector3(
                Mathf.Sin(t * s.x + p.x) + 0.3f * Mathf.Sin(t * s.x * 2.7f + p.y),
                0.6f * Mathf.Sin(t * s.y + p.y) + 0.2f * Mathf.Sin(t * s.y * 3.1f + p.z),
                Mathf.Sin(t * s.z + p.z)) * wander;

            // Glow only during the first part of each cycle, as a smooth sin^2 swell.
            var cycle = Mathf.Repeat(t / _period[i] + _blinkOffset[i], 1f);
            var pulse = cycle < onFraction ? Mathf.Sin(Mathf.PI * cycle / onFraction) : 0f;
            var glow = minGlow + (1f - minGlow) * pulse * pulse;

            _particles[i].position = _home[i] + offset;
            _particles[i].startSize = _size[i] * (0.75f + 0.25f * glow);
            _particles[i].startColor = new Color32(255, 255, 255, (byte)(glow * 255f));
        }
        _system.SetParticles(_particles, _particles.Length);
    }
}
