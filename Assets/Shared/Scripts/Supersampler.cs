using UnityEngine;
using UnityEngine.Rendering;

// Renders the camera at `factor` times the output size (with MSAA) and averages it down into
// the output texture that goes to the virtual camera. Thin geometry smaller than a pixel at 1280x720 (fir
// needles, distant branches, wires) turns into noise with MSAA alone; supersampling averages
// it into soft coverage. With factor 2 a bilinear blit to half size is an exact 2x2 box filter.
[RequireComponent(typeof(Camera))]
public class Supersampler : MonoBehaviour
{
    [SerializeField] RenderTexture output;
    [SerializeField, Range(1, 3)] int factor = 2;
    [SerializeField, Range(1, 8)] int msaa = 4;

    Camera _camera;
    RenderTexture _highRes;

    void OnEnable()
    {
        _camera = GetComponent<Camera>();
        if (output == null) output = _camera.targetTexture;
        if (output == null || factor <= 1) return;

        var descriptor = output.descriptor;
        descriptor.width *= factor;
        descriptor.height *= factor;
        descriptor.msaaSamples = Mathf.ClosestPowerOfTwo(msaa);
        descriptor.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.D24_UNorm_S8_UInt;
        descriptor.useMipMap = false;
        descriptor.autoGenerateMips = false;
        _highRes = new RenderTexture(descriptor) { name = "Supersampled Camera", filterMode = FilterMode.Bilinear };
        _highRes.Create();

        _camera.targetTexture = _highRes;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    void OnDisable()
    {
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        if (_camera != null && output != null) _camera.targetTexture = output;
        if (_highRes == null) return;
        _highRes.Release();
        Destroy(_highRes);
        _highRes = null;
    }

    void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera || _highRes == null) return;
        var command = CommandBufferPool.Get("Supersample Downscale");
        command.Blit(_highRes, output);
        SceneTransition.Process(command, output); // fundido entre escenas, en la imagen que sale por la cámara virtual
        PersonCompositor.Process(command, output, _camera); // la persona encima, iluminada por la escena
        VirtualCamera.Send(command, output); // y la imagen final, a la cámara virtual
        context.ExecuteCommandBuffer(command);
        CommandBufferPool.Release(command);
        context.Submit();
    }
}
