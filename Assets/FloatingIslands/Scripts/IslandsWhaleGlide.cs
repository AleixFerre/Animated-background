using UnityEngine;

// A faint whale gliding very slowly through the distant sky. It travels `travel` metres
// along local x over `duration` seconds, fading in at the start and out at the end as if
// through haze, then starts again. It undulates gently and noses up and down with it.
// Fading writes _BaseColor alpha through a property block, so it works with any URP
// material that has _BaseColor (the placeholder quad or a real model).
public class IslandsWhaleGlide : MonoBehaviour
{
    [SerializeField] Renderer[] renderers;
    [SerializeField] float travel = 200f;
    [SerializeField] float duration = 150f;
    [SerializeField, Range(0.01f, 0.5f)] float fadeFraction = 0.2f;
    [SerializeField] float undulation = 3f;
    [SerializeField] float undulationPeriod = 22f;
    [SerializeField] float pitchDegrees = 3f;
    [SerializeField] float startTimeOffset = 30f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Vector3 _basePosition;
    Quaternion _baseRotation;
    Color[] _baseColors;
    MaterialPropertyBlock _block;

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
    }

    void Update()
    {
        // Start part-way along the path so the whale is already visible when the call starts.
        var t = Time.time + startTimeOffset;
        var k = Mathf.Repeat(t, duration) / duration;
        var a = t * Mathf.PI * 2f / undulationPeriod;

        transform.localPosition = _basePosition + new Vector3(k * travel, Mathf.Sin(a) * undulation, 0f);
        transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, Mathf.Cos(a) * pitchDegrees);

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
}
