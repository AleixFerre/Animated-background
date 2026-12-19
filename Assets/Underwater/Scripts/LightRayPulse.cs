using UnityEngine;

// Slowly breathes the opacity of the god rays and sways them a degree or two around
// their top (the water surface), each ray on its own noise so they never pulse together.
// Every child of rayRoot is one ray, pivoted at its top; its renderers get the color
// through a property block, so all rays can share one additive material.
public class LightRayPulse : MonoBehaviour
{
    [SerializeField] Transform rayRoot;
    [SerializeField, ColorUsage(false, true)] Color tint = Color.white;
    [SerializeField, Range(0f, 1f)] float pulse = 0.7f;
    [SerializeField] float pulseSpeed = 0.06f;
    [SerializeField] float swayDegrees = 1.5f;
    [SerializeField] float swaySpeed = 0.03f;
    [SerializeField] float seed = 3f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Transform[] _rays;
    Renderer[][] _renderers;
    Quaternion[] _rest;
    MaterialPropertyBlock _block;

    void Start()
    {
        _block = new MaterialPropertyBlock();
        var count = rayRoot != null ? rayRoot.childCount : 0;
        _rays = new Transform[count];
        _renderers = new Renderer[count][];
        _rest = new Quaternion[count];
        for (var i = 0; i < count; i++)
        {
            _rays[i] = rayRoot.GetChild(i);
            _renderers[i] = _rays[i].GetComponentsInChildren<Renderer>();
            _rest[i] = _rays[i].localRotation;
        }
    }

    void Update()
    {
        var t = Time.time;
        for (var i = 0; i < _rays.Length; i++)
        {
            var noise = Mathf.PerlinNoise(seed + i * 7.3f, t * pulseSpeed);
            var brightness = 1f - pulse + pulse * Mathf.Clamp01((noise - 0.2f) / 0.6f);
            _block.SetColor(BaseColorId, tint * brightness);
            var renderers = _renderers[i];
            for (var r = 0; r < renderers.Length; r++) renderers[r].SetPropertyBlock(_block);

            var sway = (Mathf.PerlinNoise(seed + 50f + i * 3.1f, t * swaySpeed) - 0.5f) * 2f * swayDegrees;
            _rays[i].localRotation = _rest[i] * Quaternion.Euler(0f, 0f, sway);
        }
    }
}
