using UnityEngine;

// Fills the particle system with fixed stars on a dome in front of the camera and makes
// them twinkle. Stars never die or move; only their alpha changes. Swapping the star
// sprite is a material change on the ParticleSystemRenderer, this script stays.
[RequireComponent(typeof(ParticleSystem))]
public class StarField : MonoBehaviour
{
    [SerializeField] int count = 450;
    [SerializeField] float radius = 850f;
    [SerializeField] Vector2 elevationRange = new(1.5f, 65f);
    [SerializeField] Vector2 azimuthRange = new(-75f, 75f);
    [SerializeField] Vector2 sizeRange = new(2.5f, 7f);
    [SerializeField, Range(0f, 1f)] float twinkle = 0.6f;
    [SerializeField] Vector2 twinkleSpeedRange = new(0.6f, 2.2f);
    [SerializeField] int seed = 6;

    static readonly Color32[] Palette =
    {
        new(255, 255, 255, 255), new(255, 255, 255, 255), new(255, 255, 255, 255),
        new(200, 220, 255, 255), new(255, 236, 205, 255),
    };

    ParticleSystem _system;
    ParticleSystem.Particle[] _particles;
    float[] _speed;
    float[] _phase;
    byte[] _alpha;

    void Start()
    {
        _system = GetComponent<ParticleSystem>();
        var random = new System.Random(seed);
        float Range(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)random.NextDouble());

        _particles = new ParticleSystem.Particle[count];
        _speed = new float[count];
        _phase = new float[count];
        _alpha = new byte[count];

        var sinMin = Mathf.Sin(elevationRange.x * Mathf.Deg2Rad);
        var sinMax = Mathf.Sin(elevationRange.y * Mathf.Deg2Rad);
        for (var i = 0; i < count; i++)
        {
            // Uniform over the dome's area, so the sky isn't crowded near the zenith.
            var elevation = Mathf.Asin(Mathf.Lerp(sinMin, sinMax, (float)random.NextDouble()));
            var azimuth = Range(azimuthRange) * Mathf.Deg2Rad;
            var direction = new Vector3(
                Mathf.Cos(elevation) * Mathf.Sin(azimuth),
                Mathf.Sin(elevation),
                Mathf.Cos(elevation) * Mathf.Cos(azimuth));

            var small = (float)random.NextDouble();
            var color = Palette[random.Next(Palette.Length)];
            _alpha[i] = (byte)(140 + random.Next(116));

            _particles[i] = new ParticleSystem.Particle
            {
                position = direction * radius,
                startSize = Mathf.Lerp(sizeRange.x, sizeRange.y, small * small),
                startColor = color,
                startLifetime = 100000f,
                remainingLifetime = 100000f,
            };
            _speed[i] = Range(twinkleSpeedRange);
            _phase[i] = (float)random.NextDouble() * Mathf.PI * 2f;
        }

        _system.SetParticles(_particles, count);
        if (!_system.isPlaying) _system.Play();
    }

    void Update()
    {
        if (_particles == null) return;
        var t = Time.time;
        for (var i = 0; i < _particles.Length; i++)
        {
            var wave = 0.5f + 0.5f * Mathf.Sin(t * _speed[i] + _phase[i]);
            var color = _particles[i].startColor;
            color.a = (byte)(_alpha[i] * (1f - twinkle * wave));
            _particles[i].startColor = color;
        }
        _system.SetParticles(_particles, _particles.Length);
    }
}
