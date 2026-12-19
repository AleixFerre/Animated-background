using UnityEngine;

// Scrolls the texture of every renderer under this slot sideways and lets its opacity
// breathe a little. It finds the renderers itself, so it keeps working when the
// placeholder quad is swapped for the real fog sheet (any material with _BaseMap and
// _BaseColor, e.g. URP Unlit). Uses a property block: the shared material is untouched.
public class ForestFogDrift : MonoBehaviour
{
    [SerializeField] float scrollSpeed = 0.004f; // texture repeats per second
    [SerializeField, Range(0f, 1f)] float breathe = 0.35f;
    [SerializeField] float breathePeriod = 25f;
    [SerializeField] float seed;

    static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    Renderer[] _renderers;
    Vector4[] _st;
    Color[] _color;
    MaterialPropertyBlock _block;

    void OnEnable()
    {
        _block ??= new MaterialPropertyBlock();
        _renderers = GetComponentsInChildren<Renderer>();
        _st = new Vector4[_renderers.Length];
        _color = new Color[_renderers.Length];
        for (var i = 0; i < _renderers.Length; i++)
        {
            var material = _renderers[i].sharedMaterial;
            _st[i] = material != null && material.HasProperty(BaseMapStId) ? material.GetVector(BaseMapStId) : new Vector4(1f, 1f, 0f, 0f);
            _color[i] = material != null && material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
        }
    }

    void Update()
    {
        var t = Time.time;
        var offset = t * scrollSpeed;
        // Perlin rather than a sine so the thickening and thinning never looks periodic.
        var density = 1f - breathe * Mathf.PerlinNoise(seed, t / breathePeriod);
        for (var i = 0; i < _renderers.Length; i++)
        {
            if (_renderers[i] == null) continue;
            var st = _st[i];
            st.z += offset;
            var color = _color[i];
            color.a *= density;
            _renderers[i].GetPropertyBlock(_block);
            _block.SetVector(BaseMapStId, st);
            _block.SetColor(BaseColorId, color);
            _renderers[i].SetPropertyBlock(_block);
        }
    }
}
