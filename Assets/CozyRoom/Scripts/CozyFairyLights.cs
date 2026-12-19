using UnityEngine;

// Twinkles a string of fairy-light bulbs. Bulbs cycle through the palette like a real
// string and each one pulses slowly at its own speed; a few dip much deeper than the rest,
// so the string feels alive without anything flashing. The room lights that stand in for
// the bulbs' glow on the wall only breathe a little: they light a large area, and big
// brightness changes there turn into compression noise.
public class CozyFairyLights : MonoBehaviour
{
    [SerializeField] Renderer[] bulbs;
    [SerializeField] Renderer[] halos;      // optional additive glow sprite per bulb (same index)
    [SerializeField] float haloStrength = 0.35f;
    [SerializeField] Color[] palette =
    {
        new(1f, 0.824f, 0.478f), new(1f, 0.62f, 0.478f), new(1f, 0.914f, 0.69f),
    };
    [SerializeField] float emission = 0.8f;
    [SerializeField, Range(0f, 1f)] float twinkle = 0.4f;   // how far an ordinary bulb dims
    [SerializeField, Range(0f, 1f)] float deepShare = 0.2f; // share of bulbs that dim almost out
    [SerializeField] Vector2 speedRange = new(0.5f, 1.3f);  // radians per second
    [SerializeField] Light[] lights;
    [SerializeField, Range(0f, 0.5f)] float lightBreath = 0.06f;
    [SerializeField] int seed = 4;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    MaterialPropertyBlock _block;
    Color[] _color;
    float[] _speed;
    float[] _phase;
    float[] _depth;
    float[] _lightBase;

    void Start()
    {
        _block = new MaterialPropertyBlock();
        var random = new System.Random(seed);
        var n = bulbs.Length;
        _color = new Color[n];
        _speed = new float[n];
        _phase = new float[n];
        _depth = new float[n];
        for (var i = 0; i < n; i++)
        {
            _color[i] = palette[i % palette.Length];
            _speed[i] = Mathf.Lerp(speedRange.x, speedRange.y, (float)random.NextDouble());
            _phase[i] = (float)random.NextDouble() * Mathf.PI * 2f;
            _depth[i] = random.NextDouble() < deepShare ? 0.85f : twinkle;
        }

        _lightBase = new float[lights.Length];
        for (var i = 0; i < lights.Length; i++)
            if (lights[i] != null) _lightBase[i] = lights[i].intensity;
    }

    void Update()
    {
        var t = Time.time;
        for (var i = 0; i < bulbs.Length; i++)
        {
            if (bulbs[i] == null) continue;
            // Squaring the wave keeps bulbs near full brightness most of the time and makes
            // the dips short, which reads as twinkling rather than blinking.
            var wave = 0.5f + 0.5f * Mathf.Sin(t * _speed[i] + _phase[i]);
            var k = 1f - _depth[i] * wave * wave;
            _block.SetColor(BaseColorId, _color[i]);
            _block.SetColor(EmissionId, _color[i] * (emission * k));
            bulbs[i].SetPropertyBlock(_block);
            if (halos == null || i >= halos.Length || halos[i] == null) continue;
            _block.Clear();
            var glow = _color[i] * (haloStrength * k);
            glow.a = 1f;
            _block.SetColor(BaseColorId, glow);
            halos[i].SetPropertyBlock(_block);
            _block.Clear();
        }

        for (var i = 0; i < lights.Length; i++)
            if (lights[i] != null)
                lights[i].intensity = _lightBase[i] * (1f + lightBreath * Mathf.Sin(t * 0.45f + i * 1.7f));
    }
}
