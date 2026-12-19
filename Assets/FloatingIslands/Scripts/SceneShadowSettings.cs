using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Main-light shadows tuned for this scene while it is loaded, and the pipeline's own values put
// back when it unloads, so other scenes keep their sharp near shadows. Runtime only: editing the
// asset at edit time would save the change into it.
// The islands sit 70-125 m from a still camera, farther than the project-wide 50 m. With the
// project's four cascades the first two would cover the empty sky in front of the camera and
// the islands would get 1024 px cascades: big texels that, with the low project bias, give
// shadow acne (dithered dark stripes) that crawls every frame as the islands bob. One cascade at
// 4096 px and a stronger bias keep their shadows clean and still.
public class SceneShadowSettings : MonoBehaviour
{
    [SerializeField] float distance = 150f;
    [SerializeField] int resolution = 4096;
    [SerializeField] float depthBias = 1.2f;
    [SerializeField] float normalBias = 1.0f;

    UniversalRenderPipelineAsset _asset;
    float _distance, _depthBias, _normalBias;
    int _cascades, _resolution;

    void OnEnable()
    {
        _asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (_asset == null) return;
        _distance = _asset.shadowDistance;
        _cascades = _asset.shadowCascadeCount;
        _resolution = _asset.mainLightShadowmapResolution;
        _depthBias = _asset.shadowDepthBias;
        _normalBias = _asset.shadowNormalBias;
        _asset.shadowDistance = distance;
        _asset.shadowCascadeCount = 1;
        _asset.mainLightShadowmapResolution = resolution;
        _asset.shadowDepthBias = depthBias;
        _asset.shadowNormalBias = normalBias;
    }

    void OnDisable()
    {
        if (_asset == null) return;
        _asset.shadowDistance = _distance;
        _asset.shadowCascadeCount = _cascades;
        _asset.mainLightShadowmapResolution = _resolution;
        _asset.shadowDepthBias = _depthBias;
        _asset.shadowNormalBias = _normalBias;
    }
}
