using System;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

/// <summary>
/// Recorta a la persona de la imagen de la cámara con una red neuronal, en la GPU y sin salir del
/// programa: Robust Video Matting (RVM, MobileNetV3) de Peter Lin y otros, versión 1.0.0 con su
/// licencia Apache 2.0 (Resources/RVM.onnx y RVM-LICENSE.txt, preparada con
/// Tools/PersonSegmentation/prepare_rvm.py) y ejecutada con el Inference Engine de Unity. Funciona
/// igual en Windows, macOS y Linux y con cualquier GPU con compute shaders (si no hay, con el
/// backend de píxeles).
///
/// Es una red de matting de vídeo: da el alfa (cuánto de persona tiene cada píxel, con el pelo y los
/// bordes semitransparentes) directamente a 1280×720. Por dentro reduce la imagen a 512×288
/// (downsample_ratio 0,4, fijo en el modelo) y la vuelve a agrandar con un filtro guiado por la
/// imagen. Tiene memoria: cada fotograma recibe lo que la red recordaba del anterior
/// (r1..r4), así que el borde no tiembla y no hace falta suavizarlo aparte. Como el Inference Engine
/// no copia salidas a otra entrada, hay dos workers que se turnan: cada uno lee la memoria que dejó
/// el otro.
///
/// Por cada fotograma nuevo de la cámara (<see cref="Run"/>) la red escribe en <see cref="Matte"/>.
/// Todo queda en la GPU: no se lee nada de vuelta.
///
/// Con <see cref="Timing"/> mide en la GPU lo que tarda cada fotograma (con -mattestudio-timing,
/// ver <see cref="PersonCompositor"/>).
/// </summary>
public sealed class PersonSegmenter : IDisposable
{
    /// <summary>Tamaño fijo de la entrada y del alfa de la red (el fotograma se escala a esto).</summary>
    public const int Width = 1280, Height = 720;
    const string ModelName = "RVM";
    const int Memories = 4;

    readonly Worker[] _workers = new Worker[2];
    readonly Tensor<float> _src;
    readonly Tensor<float>[] _zeros = new Tensor<float>[Memories];
    readonly bool _compute;
    readonly CommandBuffer _command = new() { name = "Person Segmentation" };
    readonly CustomSampler _sampler = CustomSampler.Create("MatteStudio.PersonSegmentation", true);
    readonly RenderTexture _matte;
    int _turn;
    bool _hasMemory;

    /// <summary>Alfa de la persona (canal rojo, 1280×720).</summary>
    public Texture Matte => _matte;

    /// <summary>Recorder de la GPU de cada <see cref="Run"/> (gpuElapsedNanoseconds; solo con compute shaders).</summary>
    public Recorder Timing => _sampler.GetRecorder();

    PersonSegmenter(ModelAsset asset)
    {
        _compute = SystemInfo.supportsComputeShaders;
        var backend = _compute ? BackendType.GPUCompute : BackendType.GPUPixel;
        var model = ModelLoader.Load(asset);
        for (int i = 0; i < Memories; i++)
        {
            string name = $"r{i + 1}i";
            var input = model.inputs.Find(x => x.name == name);
            if (input.name != name) throw new InvalidOperationException($"{ModelName}.onnx no tiene la entrada {name}");
            _zeros[i] = new Tensor<float>(input.shape.ToTensorShape());
        }
        _workers[0] = new Worker(model, backend);
        _workers[1] = new Worker(model, backend);
        _src = new Tensor<float>(new TensorShape(1, 3, Height, Width));
        _matte = new RenderTexture(Width, Height, 0, RenderTextureFormat.R8, RenderTextureReadWrite.Linear)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            name = "Person Matte",
        };
        _matte.Create();
        Debug.Log($"PersonSegmenter: RVM, {backend} en {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}).");
    }

    /// <summary>Carga la red (null si falta o la GPU no puede con ella).</summary>
    public static PersonSegmenter Create()
    {
        var asset = Resources.Load<ModelAsset>(ModelName);
        if (asset == null) { Debug.LogWarning($"PersonSegmenter: falta Resources/{ModelName}.onnx"); return null; }
        try { return new PersonSegmenter(asset); }
        catch (Exception e) { Debug.LogWarning($"PersonSegmenter: no se puede usar la red ({e.Message})."); return null; }
    }

    /// <summary>Busca a la persona en este fotograma (sRGB tal cual, como el de la webcam; se escala a 1280×720).</summary>
    public void Run(Texture frame)
    {
        var worker = _workers[_turn];
        var previous = _workers[1 - _turn];
        worker.SetInput("src", _src);
        for (int i = 0; i < Memories; i++)
            worker.SetInput($"r{i + 1}i", _hasMemory ? previous.PeekOutput($"r{i + 1}o") : _zeros[i]);

        _command.Clear();
        if (_compute)
        {
            _command.BeginSample(_sampler);
            _command.ToTensor(frame, _src);
            _command.ScheduleWorker(worker);
            _command.RenderToTexture(worker.PeekOutput("pha") as Tensor<float>, _matte);
            _command.EndSample(_sampler);
            Graphics.ExecuteCommandBuffer(_command);
        }
        else
        {
            // Sin compute shaders las conversiones van por su cuenta (en orden, en la misma cola).
            TextureConverter.ToTensor(frame, _src);
            worker.Schedule();
            TextureConverter.RenderToTexture(worker.PeekOutput("pha") as Tensor<float>, _matte);
        }
        _turn = 1 - _turn;
        _hasMemory = true;
    }

    /// <summary>La red olvida lo que recordaba (otra cámara u otra persona).</summary>
    public void ResetHistory() => _hasMemory = false;

    public void Dispose()
    {
        foreach (var worker in _workers) worker?.Dispose();
        _src?.Dispose();
        foreach (var zero in _zeros) zero?.Dispose();
        _command.Release();
        if (_matte != null) { _matte.Release(); Destroy(_matte); }
    }

    // También fuera de Play (la prueba numérica del Editor).
    static void Destroy(UnityEngine.Object o)
    {
        if (Application.isPlaying) UnityEngine.Object.Destroy(o);
        else UnityEngine.Object.DestroyImmediate(o);
    }
}
