using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Mirror for a flat, horizontal water surface. Each frame, before any camera renders,
// it places a second camera mirrored below the water plane and renders everything
// above the water into a texture that the water shader samples in screen space.
// The mirrored camera is kept upright (a normal right-handed camera), so its image is
// the reflection flipped vertically and no culling inversion is needed.
[RequireComponent(typeof(Renderer))]
public class PlanarReflection : MonoBehaviour
{
    [SerializeField] Camera sourceCamera;
    [Tooltip("Relative to the source camera, which Supersampler renders at 2x the output size.")]
    [SerializeField, Range(0.25f, 1f)] float resolutionScale = 0.5f;
    [Tooltip("MSAA samples for the reflection; smooths edges and cut-out foliage.")]
    [SerializeField, Range(1, 8)] int antiAliasing = 4;
    [SerializeField] LayerMask reflectionLayers = ~(1 << 4); // everything but Water
    [SerializeField] float clipPlaneOffset = 0.05f;

    static readonly int ReflectionTextureId = Shader.PropertyToID("_PlanarReflectionTex");

    Camera _camera;
    RenderTexture _texture;

    void OnEnable() => RenderPipelineManager.beginContextRendering += OnBeginContextRendering;

    void OnDisable()
    {
        RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
        if (_camera != null) Destroy(_camera.gameObject);
        if (_texture != null)
        {
            _texture.Release();
            Destroy(_texture);
        }
        _camera = null;
        _texture = null;
    }

    void OnBeginContextRendering(ScriptableRenderContext context, List<Camera> cameras)
    {
        if (sourceCamera == null) return;
        EnsureResources();
        Sync();
    }

    void EnsureResources()
    {
        var width = Mathf.Max(64, Mathf.RoundToInt(sourceCamera.pixelWidth * resolutionScale));
        var height = Mathf.Max(64, Mathf.RoundToInt(sourceCamera.pixelHeight * resolutionScale));
        if (_texture == null || _texture.width != width || _texture.height != height)
        {
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
            }
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR)
            {
                name = "Planar Reflection",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                antiAliasing = Mathf.ClosestPowerOfTwo(antiAliasing),
            };
            Shader.SetGlobalTexture(ReflectionTextureId, _texture);
        }

        if (_camera != null) return;
        var go = new GameObject("Reflection Camera") { hideFlags = HideFlags.DontSave };
        _camera = go.AddComponent<Camera>();
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        data.requiresColorTexture = false;
        data.requiresDepthTexture = false;
    }

    void Sync()
    {
        _camera.fieldOfView = sourceCamera.fieldOfView;
        _camera.nearClipPlane = sourceCamera.nearClipPlane;
        _camera.farClipPlane = sourceCamera.farClipPlane;
        _camera.aspect = sourceCamera.aspect;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = sourceCamera.backgroundColor;
        _camera.cullingMask = reflectionLayers;
        _camera.allowMSAA = false;
        _camera.targetTexture = _texture;
        _camera.depth = sourceCamera.depth - 1f;

        var waterHeight = transform.position.y;
        var source = sourceCamera.transform;
        var position = source.position;
        var forward = source.forward;
        var up = source.up;
        _camera.transform.SetPositionAndRotation(
            new Vector3(position.x, 2f * waterHeight - position.y, position.z),
            Quaternion.LookRotation(new Vector3(forward.x, -forward.y, forward.z), new Vector3(-up.x, up.y, -up.z)));

        // Oblique near plane at the water line, so nothing below the surface leaks in.
        _camera.ResetWorldToCameraMatrix();
        _camera.ResetProjectionMatrix();
        var worldToCamera = _camera.worldToCameraMatrix;
        var planePoint = worldToCamera.MultiplyPoint(new Vector3(0f, waterHeight + clipPlaneOffset, 0f));
        var planeNormal = worldToCamera.MultiplyVector(Vector3.up).normalized;
        _camera.projectionMatrix = _camera.CalculateObliqueMatrix(
            new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, -Vector3.Dot(planePoint, planeNormal)));
    }
}
