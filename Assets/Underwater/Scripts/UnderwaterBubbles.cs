using UnityEngine;

// Emits rising bubbles from a few vents (child transforms placed at the sides of the frame,
// away from the person): a thin, irregular stream from random vents plus an occasional
// puff of several bubbles from one vent. The particle system itself (rise, wobble, fade)
// is configured by the scene builder; this only decides where and when bubbles appear.
// Swapping the bubble sprite is a material change on the ParticleSystemRenderer.
[RequireComponent(typeof(ParticleSystem))]
public class UnderwaterBubbles : MonoBehaviour
{
    [SerializeField] Transform[] vents;
    [SerializeField] float ventRadius = 0.35f;
    [SerializeField] Vector2 streamInterval = new(0.2f, 0.8f);
    [SerializeField] Vector2 burstInterval = new(5f, 11f);
    [SerializeField] Vector2Int burstCount = new(5, 10);
    [SerializeField] Vector2 sizeRange = new(0.07f, 0.26f);
    [SerializeField] Vector2 riseSpeedRange = new(0.6f, 1.1f);
    [SerializeField] float lifetime = 14f;

    ParticleSystem _system;
    float _nextSingle;
    float _nextBurst;

    void Start()
    {
        _system = GetComponent<ParticleSystem>();
        if (!_system.isPlaying) _system.Play();
        _nextSingle = Time.time;
        _nextBurst = Time.time + Random.Range(1f, burstInterval.x);
    }

    void Update()
    {
        if (vents == null || vents.Length == 0) return;
        var t = Time.time;
        if (t >= _nextSingle)
        {
            Emit(vents[Random.Range(0, vents.Length)].position, 1);
            _nextSingle = t + Random.Range(streamInterval.x, streamInterval.y);
        }
        if (t >= _nextBurst)
        {
            Emit(vents[Random.Range(0, vents.Length)].position, Random.Range(burstCount.x, burstCount.y + 1));
            _nextBurst = t + Random.Range(burstInterval.x, burstInterval.y);
        }
    }

    void Emit(Vector3 origin, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var jitter = Random.insideUnitSphere * ventRadius;
            jitter.y = Mathf.Abs(jitter.y) * 2f;   // puffs spread upwards, not into the floor
            // Small bubbles rise slower; pick size first and derive speed from it.
            var k = Random.value;
            var emit = new ParticleSystem.EmitParams
            {
                position = origin + jitter,
                velocity = new Vector3(0f, Mathf.Lerp(riseSpeedRange.x, riseSpeedRange.y, k), 0f),
                startSize = Mathf.Lerp(sizeRange.x, sizeRange.y, k * k),
                startLifetime = lifetime,
            };
            _system.Emit(emit, 1);
        }
    }
}
