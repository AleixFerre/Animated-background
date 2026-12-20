using System;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

/// <summary>
/// Encuentra a la persona en la imagen de la cámara con una red neuronal pequeña, en la GPU y sin
/// salir del programa: MediaPipe Selfie Segmentation (versión apaisada, 256×144) de Google, licencia
/// Apache 2.0, pasada a ONNX (Resources/SelfieSegmenter.onnx, ver Tools/PersonSegmentation) y
/// ejecutada con el Inference Engine de Unity. Funciona igual en Windows, macOS y Linux y con
/// cualquier GPU con compute shaders (si no hay, con el backend de píxeles).
///
/// Por cada fotograma nuevo de la cámara (<see cref="Run"/>): reduce la imagen a 256×144
/// (<see cref="Guide"/>), la red da la probabilidad de persona de cada píxel y se mezcla con la
/// máscara anterior para que el borde no tiemble (<see cref="Mask"/>). Todo queda en la GPU: no se
/// lee nada de vuelta. El borde a resolución completa lo afina después PersonComposite.shader
/// (pase 0) con la imagen de la cámara.
///
/// Con <see cref="Timing"/> mide en la GPU lo que tarda cada fotograma (con -mattestudio-timing,
/// ver <see cref="PersonCompositor"/>).
/// </summary>
public sealed class PersonSegmenter : IDisposable
{
    public const int Width = 256, Height = 144;
    const string ModelName = "SelfieSegmenter";
    const int PassDownsample = 5, PassTemporal = 6;
    // Mezcla con la máscara anterior: base y cuánto más por unidad de cambio (los cambios pequeños,
    // ruido, se suavizan en unos fotogramas; los grandes, movimiento, pasan casi enteros).
    static readonly Vector4 TemporalBlend = new(0.4f, 1.5f, 0f, 0f);

    static readonly int BlurTexelId = Shader.PropertyToID("_BlurTexel");
    static readonly int HistoryId = Shader.PropertyToID("_History");
    static readonly int TemporalId = Shader.PropertyToID("_Temporal");

    readonly Material _material;
    readonly Worker _worker;
    readonly Tensor<float> _input;
    readonly bool _compute;
    readonly CommandBuffer _command = new() { name = "Person Segmentation" };
    readonly CustomSampler _sampler = CustomSampler.Create("MatteStudio.PersonSegmentation", true);
    RenderTexture _guide, _raw;
    readonly RenderTexture[] _masks = new RenderTexture[2];
    int _current;
    bool _hasHistory;

    /// <summary>La imagen que ve la red (256×144), para afinar el borde.</summary>
    public Texture Guide => _guide;

    /// <summary>Probabilidad de persona (canal rojo, 256×144), suavizada en el tiempo.</summary>
    public Texture Mask => _masks[_current];

    /// <summary>Recorder de la GPU de cada <see cref="Run"/> (gpuElapsedNanoseconds; solo con compute shaders).</summary>
    public Recorder Timing => _sampler.GetRecorder();

    PersonSegmenter(Material material, ModelAsset asset)
    {
        _material = material;
        _compute = SystemInfo.supportsComputeShaders;
        _worker = new Worker(ModelLoader.Load(asset), _compute ? BackendType.GPUCompute : BackendType.GPUPixel);
        _input = new Tensor<float>(new TensorShape(1, 3, Height, Width));
        _guide = NewTexture(RenderTextureFormat.ARGBHalf);
        _raw = NewTexture(RenderTextureFormat.ARGBHalf);
        _masks[0] = NewTexture(RenderTextureFormat.RHalf);
        _masks[1] = NewTexture(RenderTextureFormat.RHalf);
        Debug.Log($"PersonSegmenter: {(_compute ? "GPUCompute" : "GPUPixel")} en {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}).");
    }

    /// <summary>Carga la red (null si falta o la GPU no puede con ella).</summary>
    public static PersonSegmenter Create(Material material)
    {
        var asset = Resources.Load<ModelAsset>(ModelName);
        if (asset == null) { Debug.LogWarning($"PersonSegmenter: falta Resources/{ModelName}.onnx"); return null; }
        try { return new PersonSegmenter(material, asset); }
        catch (Exception e) { Debug.LogWarning($"PersonSegmenter: no se puede usar la red ({e.Message})."); return null; }
    }

    /// <summary>Busca a la persona en este fotograma (sRGB tal cual, como el de la webcam).</summary>
    public void Run(Texture frame)
    {
        _command.Clear();
        if (_compute) _command.BeginSample(_sampler);
        _command.SetGlobalVector(BlurTexelId, new Vector4(1f / Width, 1f / Height));
        _command.Blit(frame, _guide, _material, PassDownsample);
        if (_compute)
        {
            _command.ToTensor(_guide, _input);
            _command.ScheduleWorker(_worker, _input);
            _command.RenderToTexture(_worker.PeekOutput() as Tensor<float>, _raw);
        }
        else
        {
            // Sin compute shaders las conversiones van por su cuenta (en orden, en la misma cola).
            Graphics.ExecuteCommandBuffer(_command);
            _command.Clear();
            TextureConverter.ToTensor(_guide, _input);
            _worker.Schedule(_input);
            TextureConverter.RenderToTexture(_worker.PeekOutput() as Tensor<float>, _raw);
        }
        int next = 1 - _current;
        _command.SetGlobalTexture(HistoryId, _masks[_current]);
        _command.SetGlobalVector(TemporalId, _hasHistory ? TemporalBlend : Vector4.one);
        _command.Blit(_raw, _masks[next], _material, PassTemporal);
        if (_compute) _command.EndSample(_sampler);
        Graphics.ExecuteCommandBuffer(_command);
        _current = next;
        _hasHistory = true;
    }

    /// <summary>La próxima máscara empieza de cero (otra cámara u otra persona).</summary>
    public void ResetHistory() => _hasHistory = false;

    public void Dispose()
    {
        _worker?.Dispose();
        _input?.Dispose();
        _command.Release();
        foreach (var rt in new[] { _guide, _raw, _masks[0], _masks[1] })
            if (rt != null) { rt.Release(); Destroy(rt); }
    }

    // También fuera de Play (la prueba numérica del Editor).
    static void Destroy(UnityEngine.Object o)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(o);
        else UnityEngine.Object.DestroyImmediate(o);
    }

    static RenderTexture NewTexture(RenderTextureFormat format)
    {
        var rt = new RenderTexture(Width, Height, 0, format, RenderTextureReadWrite.Linear)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            name = "Person Segmentation",
        };
        rt.Create();
        return rt;
    }
}
