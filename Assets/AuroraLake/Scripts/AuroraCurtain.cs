using UnityEngine;

// Placeholder aurora: a row of additive quads laid out along a slowly travelling wave.
// Each panel turns with the wave and stretches and brightens with its own noise, which
// reads as a folding curtain from far away. The real asset will be a single ribbon mesh
// with a scrolling-noise shader; this component goes away together with the placeholder.
public class AuroraCurtain : MonoBehaviour
{
    [SerializeField] Transform panelRoot;

    [Header("Shape")]
    [SerializeField] float width = 1000f;
    [SerializeField] float baseHeight = 60f;
    [SerializeField] float height = 130f;
    [SerializeField, Range(1f, 2.5f)] float panelOverlap = 1.6f;
    [SerializeField, Range(0f, 0.6f)] float heightVariation = 0.3f;
    [SerializeField] float baseVariation = 18f;

    [Header("Wave")]
    [SerializeField] float depthAmplitude = 60f;
    [SerializeField] float waveCycles = 1.3f;
    [SerializeField] float waveSpeed = 0.03f;
    [SerializeField, Range(0f, 1f)] float foldStrength = 0.8f;

    [Header("Light")]
    [SerializeField, ColorUsage(false, true)] Color tint = Color.white;
    [SerializeField, Range(0f, 1f)] float flicker = 0.5f;
    [SerializeField] float flickerSpeed = 0.15f;
    [SerializeField] float seed;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Transform[] _panels;
    Renderer[] _renderers;
    MaterialPropertyBlock _block;

    void OnEnable() => Collect();

    void Update() => Pose(Time.time);

    public void Collect()
    {
        _block ??= new MaterialPropertyBlock();
        if (panelRoot == null)
        {
            _panels = new Transform[0];
            _renderers = new Renderer[0];
            return;
        }
        var count = panelRoot.childCount;
        _panels = new Transform[count];
        _renderers = new Renderer[count];
        for (var i = 0; i < count; i++)
        {
            _panels[i] = panelRoot.GetChild(i);
            _renderers[i] = _panels[i].GetComponent<Renderer>();
        }
    }

    // Lays the panels out for time t. Public so the scene builder can pose them in edit mode.
    public void Pose(float t)
    {
        if (_panels == null || _block == null) Collect();
        var count = _panels.Length;
        if (count == 0) return;

        var panelWidth = width / count * panelOverlap;
        var phase = t * waveSpeed * Mathf.PI * 2f;
        var step = width / Mathf.Max(1, count - 1);

        for (var i = 0; i < count; i++)
        {
            var s = count == 1 ? 0.5f : i / (float)(count - 1);
            var x = (s - 0.5f) * width;
            var z = Depth(s, phase);

            // Turn each panel along the curve so the row folds like a curtain.
            var slope = (Depth(s + 0.5f / count, phase) - Depth(s - 0.5f / count, phase)) / step;
            var yaw = -Mathf.Atan(slope) * Mathf.Rad2Deg * foldStrength;

            var stretch = Mathf.PerlinNoise(seed + 40f + s * 3f, t * flickerSpeed * 0.7f);
            var h = height * (1f - heightVariation + heightVariation * 2f * stretch);
            // A ragged lower edge: with every panel at the same base it reads as a flat band.
            var lift = (Mathf.PerlinNoise(seed + 80f + s * 4f, t * flickerSpeed * 0.5f) - 0.5f) * 2f * baseVariation;

            var panel = _panels[i];
            panel.localPosition = new Vector3(x, baseHeight + lift + h * 0.5f, z);
            panel.localRotation = Quaternion.Euler(0f, yaw, 0f);
            panel.localScale = new Vector3(panelWidth, h, 1f);

            var noise = Mathf.Clamp01((Mathf.PerlinNoise(seed + s * 6f, t * flickerSpeed) - 0.2f) / 0.6f);
            var brightness = 1f - flicker + flicker * noise;
            var endFade = Mathf.SmoothStep(0f, 1f, Mathf.Min(s, 1f - s) * 6f);

            if (_renderers[i] == null) continue;
            _block.SetColor(BaseColorId, tint * (brightness * endFade));
            _renderers[i].SetPropertyBlock(_block);
        }
    }

    float Depth(float s, float phase)
    {
        var a = s * waveCycles * Mathf.PI * 2f + phase;
        return Mathf.Sin(a) * depthAmplitude
             + Mathf.Sin(a * 2.3f + 1.7f + phase * 0.6f) * depthAmplitude * 0.35f;
    }
}
