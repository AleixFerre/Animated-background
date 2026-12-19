using UnityEngine;

// Slow "breathing" of a warm lamp: the lights, the glowing shade (emission) and the halo
// sprite rise and fall together. The amplitude is small and the periods long because the
// whole wall brightens with the light, and the video encoder handles big, fast changes badly.
// Base values are read from the materials and the light at start, so the real lamp's
// own settings are kept: after swapping the asset, only re-assign the renderers.
public class CozyLampGlow : MonoBehaviour
{
    [SerializeField] Light[] lampLights;   // shade spill plus the up/down light cones
    [SerializeField] Renderer[] emissive;   // their _EmissionColor is scaled
    [SerializeField] Renderer halo;         // additive sprite, its _BaseColor is scaled
    [SerializeField, Range(0f, 0.5f)] float amplitude = 0.12f;
    [SerializeField] float period = 7f;
    [SerializeField] float secondPeriod = 17.3f;

    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    MaterialPropertyBlock _block;
    Color[] _baseEmission;
    Color _haloColor;
    float[] _baseIntensity;

    void Start()
    {
        _block = new MaterialPropertyBlock();
        _baseIntensity = new float[lampLights.Length];
        for (var i = 0; i < lampLights.Length; i++)
            if (lampLights[i] != null) _baseIntensity[i] = lampLights[i].intensity;
        _baseEmission = new Color[emissive.Length];
        for (var i = 0; i < emissive.Length; i++)
            if (emissive[i] != null) _baseEmission[i] = emissive[i].sharedMaterial.GetColor(EmissionId);
        if (halo != null) _haloColor = halo.sharedMaterial.GetColor(BaseColorId);
    }

    void Update()
    {
        var t = Time.time;
        var wave = 0.65f * Mathf.Sin(t * Mathf.PI * 2f / period)
                 + 0.35f * Mathf.Sin(t * Mathf.PI * 2f / secondPeriod + 1.1f);
        var k = 1f + amplitude * wave;

        for (var i = 0; i < lampLights.Length; i++)
            if (lampLights[i] != null) lampLights[i].intensity = _baseIntensity[i] * k;
        for (var i = 0; i < emissive.Length; i++)
        {
            if (emissive[i] == null) continue;
            _block.Clear();
            _block.SetColor(EmissionId, _baseEmission[i] * k);
            emissive[i].SetPropertyBlock(_block);
        }
        if (halo != null)
        {
            _block.Clear();
            _block.SetColor(BaseColorId, _haloColor * k);
            halo.SetPropertyBlock(_block);
        }
    }
}
