using UnityEngine;
using UnityEngine.Rendering;

// Renders the camera at `factor` times the output size (with MSAA) and averages it down into
// the output texture that goes to the virtual camera. Thin geometry smaller than a pixel at 1280x720 (fir
// needles, distant branches, wires) turns into noise with MSAA alone; supersampling averages
// it into soft coverage. With factor 2 a bilinear blit to half size is an exact 2x2 box filter.
//
// The window shows the output stretched to its own size, so on a big window 1280x720 looks soft. The scene editor
// asks for a sharper copy with DisplayAt: then the frame (transition and person included) is made at the window's
// size and the output is that frame scaled down, so the call still gets the same picture.
[RequireComponent(typeof(Camera))]
public class Supersampler : MonoBehaviour
{
    [SerializeField] RenderTexture output;
    [SerializeField, Range(1, 3)] int factor = 2;
    [SerializeField, Range(1, 8)] int msaa = 4;

    Camera _camera;
    RenderTexture _highRes, _display;
    static Supersampler _live;

    /// <summary>The picture that goes to the virtual camera right now (the output of the active scene's camera), for the
    /// studio window to show; null while no scene camera is on.</summary>
    public static RenderTexture LiveOutput => _live != null ? _live.output : null;

    /// <summary>
    /// The final frame at about that size (pixels of the picture in the window), for the window to show instead of
    /// the output; never smaller than the output nor bigger than what the camera renders. Without supersampling
    /// it's the output itself.
    /// </summary>
    public RenderTexture DisplayAt(int width, int height)
    {
        if (_highRes == null) return output;
        width = Mathf.Clamp(width, output.width, _highRes.width);
        height = Mathf.Clamp(height, output.height, _highRes.height);
        if (_display != null && _display.width == width && _display.height == height) return _display;
        ReleaseDisplay();
        var descriptor = output.descriptor;
        descriptor.width = width;
        descriptor.height = height;
        descriptor.msaaSamples = 1;
        descriptor.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
        descriptor.depthBufferBits = 0;
        descriptor.useMipMap = false;
        descriptor.autoGenerateMips = false;
        _display = new RenderTexture(descriptor) { name = "Supersampled Display", filterMode = FilterMode.Bilinear };
        _display.Create();
        return _display;
    }

    void ReleaseDisplay()
    {
        if (_display == null) return;
        _display.Release();
        Destroy(_display);
        _display = null;
    }

    void OnEnable()
    {
        _camera = GetComponent<Camera>();
        if (output == null) output = _camera.targetTexture;
        _live = this;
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
        if (_live == this) _live = null;
        if (_camera != null && output != null) _camera.targetTexture = output;
        ReleaseDisplay();
        if (_highRes == null) return;
        _highRes.Release();
        Destroy(_highRes);
        _highRes = null;
    }

    void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera || _highRes == null) return;
        var command = CommandBufferPool.Get("Supersample Downscale");
        var frame = _display != null ? _display : output;
        command.Blit(_highRes, frame);
        SceneTransition.Process(command, frame); // fundido entre escenas, en la imagen que sale por la cámara virtual
        PersonCompositor.Process(command, frame, _camera); // la persona encima, iluminada por la escena
        if (frame != output) command.Blit(frame, output);
        VirtualCamera.Send(command, output); // y la imagen final, a la cámara virtual
        context.ExecuteCommandBuffer(command);
        CommandBufferPool.Release(command);
        context.Submit();
    }
}
