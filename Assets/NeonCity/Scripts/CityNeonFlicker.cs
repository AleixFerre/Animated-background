using UnityEngine;

// Neon sign that is steady most of the time, with a faint hum, and every so often stutters
// for a moment like a tired transformer. Brightness goes through a MaterialPropertyBlock
// (never the shared material asset), so it works for whatever renderers end up under the
// slot: the placeholder tubes now, the real sign mesh later (set colorProperty to
// "_EmissionColor" for a Lit material). Extra renderers and lights, e.g. the reflection
// on the sill and the room spill light, flicker in sync.
public class CityNeonFlicker : MonoBehaviour
{
    [SerializeField] string colorProperty = "_BaseColor";
    [SerializeField] Renderer[] extraRenderers;
    [SerializeField] Light[] lights;
    [SerializeField] Vector2 intervalRange = new(7f, 16f);
    [SerializeField] float firstDelay = 4f;
    [SerializeField] float burstDuration = 0.7f;
    [SerializeField] float burstRate = 8f;
    [SerializeField, Range(0f, 1f)] float dimLevel = 0.2f;
    [SerializeField, Range(0f, 0.2f)] float hum = 0.04f;

    Renderer[] _renderers;
    Color[] _baseColors;
    float[] _baseIntensities;
    MaterialPropertyBlock _block;
    int _colorId;
    float _nextBurst;
    float _burstStart = -1f;
    float _burstSeed;
    float _applied = -1f;

    void Start()
    {
        _colorId = Shader.PropertyToID(colorProperty);
        _block = new MaterialPropertyBlock();

        var own = GetComponentsInChildren<Renderer>(true);
        var extra = extraRenderers ?? new Renderer[0];
        _renderers = new Renderer[own.Length + extra.Length];
        own.CopyTo(_renderers, 0);
        extra.CopyTo(_renderers, own.Length);

        _baseColors = new Color[_renderers.Length];
        for (var i = 0; i < _renderers.Length; i++)
        {
            var material = _renderers[i] != null ? _renderers[i].sharedMaterial : null;
            _baseColors[i] = material != null && material.HasProperty(_colorId) ? material.GetColor(_colorId) : Color.white;
        }

        lights ??= new Light[0];
        _baseIntensities = new float[lights.Length];
        for (var i = 0; i < lights.Length; i++) _baseIntensities[i] = lights[i] != null ? lights[i].intensity : 0f;

        _nextBurst = Time.time + firstDelay;
    }

    void Update()
    {
        var t = Time.time;
        var brightness = 1f - hum * (0.5f + 0.5f * Mathf.Sin(t * 7.3f) * Mathf.Sin(t * 2.1f));

        if (_burstStart < 0f && t >= _nextBurst)
        {
            _burstStart = t;
            _burstSeed = Random.value * 100f;
        }
        if (_burstStart >= 0f)
        {
            var elapsed = t - _burstStart;
            if (elapsed >= burstDuration)
            {
                _burstStart = -1f;
                _nextBurst = t + Random.Range(intervalRange.x, intervalRange.y);
            }
            else
            {
                // Held steps rather than a smooth wave: neon cuts in and out, it doesn't fade.
                var step = Mathf.Floor(elapsed * burstRate);
                if (Hash(step + _burstSeed) < 0.55f) brightness *= dimLevel;
            }
        }

        if (Mathf.Abs(brightness - _applied) < 0.005f) return;
        _applied = brightness;
        Apply(brightness);
    }

    void Apply(float brightness)
    {
        for (var i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] == null) continue;
            _block.SetColor(_colorId, _baseColors[i] * brightness);
            _renderers[i].SetPropertyBlock(_block);
        }
        for (var i = 0; i < lights.Length; i++)
            if (lights[i] != null) lights[i].intensity = _baseIntensities[i] * brightness;
    }

    static float Hash(float x)
    {
        var s = Mathf.Sin(x * 12.9898f) * 43758.5453f;
        return s - Mathf.Floor(s);
    }
}
