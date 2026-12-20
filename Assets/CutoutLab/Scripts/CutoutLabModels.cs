using System;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

/// <summary>
/// Las redes que compara <see cref="CutoutLab"/>. Todas reciben el mismo fotograma (1280×720, valores
/// sRGB en una textura lineal, como el de <see cref="PersonCompositor"/>) y dejan el recorte a esa
/// resolución en <see cref="Matte"/>. Lo que tardan en la GPU (red y pases propios) lo mide un
/// CustomSampler por red.
/// </summary>
public abstract class LabModel : IDisposable
{
    public const int FrameWidth = 1280, FrameHeight = 720;
    // Pases de PersonComposite.shader.
    protected const int PassRefine = 0, PassDownsample = 5, PassTemporal = 6;
    // Mezcla con la máscara anterior, como PersonSegmenter.
    protected static readonly Vector4 TemporalBlend = new(0.4f, 1.5f, 0f, 0f);

    protected static readonly int BlurTexelId = Shader.PropertyToID("_BlurTexel");
    protected static readonly int HistoryId = Shader.PropertyToID("_History");
    protected static readonly int TemporalId = Shader.PropertyToID("_Temporal");
    protected static readonly int MaskId = Shader.PropertyToID("_Mask");
    protected static readonly int GuideId = Shader.PropertyToID("_Guide");
    protected static readonly int MaskSizeId = Shader.PropertyToID("_MaskSize");
    protected static readonly int RefineId = Shader.PropertyToID("_Refine");

    public readonly string Name, License, Detail;
    public RenderTexture Matte { get; }
    /// <summary>Por qué no funciona (falta el modelo o la GPU no puede con él); null si funciona.</summary>
    public string Error { get; protected set; }

    protected readonly Material Material;
    protected readonly CommandBuffer Command;
    readonly CustomSampler _sampler;

    protected LabModel(string name, string license, string detail, Shader composite)
    {
        Name = name; License = license; Detail = detail;
        Material = new Material(composite) { hideFlags = HideFlags.DontSave };
        Material.SetFloat("_CamGamma", 1f);
        Command = new CommandBuffer { name = "CutoutLab " + name };
        _sampler = CustomSampler.Create("CutoutLab." + name, true);
        Matte = NewTexture(FrameWidth, FrameHeight, RenderTextureFormat.R8, "Matte " + name);
    }

    public Recorder Timing => _sampler.GetRecorder();

    /// <summary>Recorta a la persona en este fotograma.</summary>
    public void Run(RenderTexture frame)
    {
        if (Error != null) return;
        Command.Clear();
        Command.BeginSample(_sampler);
        try { Schedule(frame); }
        catch (Exception e) { Error = e.Message; Debug.LogException(e); }
        Command.EndSample(_sampler);
        Graphics.ExecuteCommandBuffer(Command);
    }

    protected abstract void Schedule(RenderTexture frame);

    /// <summary>Otra fuente: se olvida lo de los fotogramas anteriores.</summary>
    public abstract void Reset();

    public virtual void Dispose()
    {
        Command.Release();
        Matte.Release();
        UnityEngine.Object.Destroy(Matte);
        UnityEngine.Object.Destroy(Material);
    }

    protected static RenderTexture NewTexture(int width, int height, RenderTextureFormat format, string name)
    {
        var rt = new RenderTexture(width, height, 0, format, RenderTextureReadWrite.Linear)
        {
            filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave, name = name,
        };
        rt.Create();
        return rt;
    }

    protected static void Release(params RenderTexture[] textures)
    {
        foreach (var rt in textures)
            if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
    }

    protected static BackendType Backend => SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.GPUPixel;

    // Los modelos que se comparan están en Assets/CutoutLab/Models (no van al repositorio; los prepara
    // Tools/PersonSegmentation/prepare_comparison_models.py). Solo en el Editor.
    protected static ModelAsset LoadModel(string file)
    {
#if UNITY_EDITOR
        return UnityEditor.AssetDatabase.LoadAssetAtPath<ModelAsset>("Assets/CutoutLab/Models/" + file);
#else
        return null;
#endif
    }
}

/// <summary>
/// Una red de segmentación a baja resolución, como la del programa: imagen reducida → probabilidad
/// de persona → mezcla con la anterior → borde afinado a 1280×720 con el pase de afinado de
/// PersonComposite.shader (bilateral conjunto guiado por la imagen).
/// </summary>
public abstract class LowResLabModel : LabModel
{
    protected readonly int Width, Height;
    protected readonly RenderTexture Guide, Raw;
    readonly RenderTexture[] _masks = new RenderTexture[2];
    readonly Vector4 _refine;
    int _current;
    bool _hasHistory;

    protected LowResLabModel(string name, string license, string detail, Shader composite, int width, int height, Vector4 refine)
        : base(name, license, detail, composite)
    {
        Width = width; Height = height; _refine = refine;
        Guide = NewTexture(width, height, RenderTextureFormat.ARGBHalf, "Guide " + name);
        Raw = NewTexture(width, height, RenderTextureFormat.RHalf, "Raw " + name);
        _masks[0] = NewTexture(width, height, RenderTextureFormat.RHalf, "Mask " + name);
        _masks[1] = NewTexture(width, height, RenderTextureFormat.RHalf, "Mask " + name);
    }

    protected sealed override void Schedule(RenderTexture frame)
    {
        Command.SetGlobalVector(BlurTexelId, new Vector4(1f / Width, 1f / Height));
        Command.Blit(frame, Guide, Material, PassDownsample);
        Infer(); // Guide -> Raw
        int next = 1 - _current;
        Command.SetGlobalTexture(HistoryId, _masks[_current]);
        Command.SetGlobalVector(TemporalId, _hasHistory ? TemporalBlend : Vector4.one);
        Command.Blit(Raw, _masks[next], Material, PassTemporal);
        _current = next;
        _hasHistory = true;
        Material.SetTexture(MaskId, _masks[_current]);
        Material.SetTexture(GuideId, Guide);
        Material.SetVector(MaskSizeId, new Vector4(Width, Height, 1f / Width, 1f / Height));
        Material.SetVector(RefineId, _refine);
        Command.Blit(frame, Matte, Material, PassRefine);
    }

    /// <summary>La red: de <see cref="Guide"/> a <see cref="Raw"/> (probabilidad de persona en rojo).</summary>
    protected abstract void Infer();

    public override void Reset() => _hasHistory = false;

    public override void Dispose()
    {
        base.Dispose();
        Release(Guide, Raw, _masks[0], _masks[1]);
    }
}

/// <summary>La de ahora: MediaPipe Selfie Segmentation apaisada (256×144), tal cual la usa el programa.</summary>
public sealed class CurrentLabModel : LowResLabModel
{
    readonly Worker _worker;
    readonly Tensor<float> _input;

    public CurrentLabModel(Shader composite)
        : base("Actual: MediaPipe Selfie", "Apache 2.0", "segmentación 256×144", composite,
               PersonSegmenter.Width, PersonSegmenter.Height, PersonCompositor.RefineParams)
    {
        var asset = Resources.Load<ModelAsset>("SelfieSegmenter");
        if (asset == null) { Error = "falta Resources/SelfieSegmenter.onnx"; return; }
        _worker = new Worker(ModelLoader.Load(asset), Backend);
        _input = new Tensor<float>(new TensorShape(1, 3, Height, Width));
    }

    protected override void Infer()
    {
        Command.ToTensor(Guide, _input);
        Command.ScheduleWorker(_worker, _input);
        Command.RenderToTexture(_worker.PeekOutput() as Tensor<float>, Raw);
    }

    public override void Dispose()
    {
        base.Dispose();
        _worker?.Dispose();
        _input?.Dispose();
    }
}

/// <summary>
/// MediaPipe Selfie Multiclass (256×256): seis clases (fondo, pelo, piel del cuerpo, piel de la cara,
/// ropa, otros); persona = 1 − fondo. La imagen 16:9 se estira al cuadrado, como hace MediaPipe.
/// </summary>
public sealed class MulticlassLabModel : LowResLabModel
{
    const int Size = 256;
    readonly Worker _worker;
    readonly Tensor<float> _input;
    static readonly TextureTransform Nhwc = new TextureTransform().SetTensorLayout(TensorLayout.NHWC);

    public MulticlassLabModel(Shader composite)
        : base("MediaPipe Selfie Multiclass", "Apache 2.0", "segmentación 256×256, 6 clases", composite,
               Size, Size, PersonCompositor.RefineParams)
    {
        var asset = LoadModel("SelfieMulticlass.tflite");
        if (asset == null) { Error = "falta Models/SelfieMulticlass.tflite"; return; }
        var source = ModelLoader.Load(asset);
        var graph = new FunctionalGraph();
        var input = graph.AddInputs(source)[0];                 // [1,256,256,3]
        var scores = Functional.Forward(source, input)[0];      // [1,256,256,6], sin normalizar
        var classes = Functional.Softmax(scores, 3);            // probabilidades
        var person = (1f - classes.Select(3, 0)).Unsqueeze(1);  // [1,1,256,256]
        _worker = new Worker(graph.Compile(person), Backend);
        _input = new Tensor<float>(new TensorShape(1, Size, Size, 3));
    }

    protected override void Infer()
    {
        Command.ToTensor(Guide, _input, Nhwc);
        Command.ScheduleWorker(_worker, _input);
        Command.RenderToTexture(_worker.PeekOutput() as Tensor<float>, Raw);
    }

    public override void Dispose()
    {
        base.Dispose();
        _worker?.Dispose();
        _input?.Dispose();
    }
}

/// <summary>
/// MODNet, versión para webcam (512×288): da un alfa suave (con pelo), no un sí/no. Cada fotograma
/// va por separado, así que lleva la misma mezcla con el anterior que las demás; el borde se afina
/// igual pero sin endurecerlo (contraste de 0 a 1).
/// </summary>
public sealed class ModnetLabModel : LowResLabModel
{
    const int W = 512, H = 288;
    readonly Worker _worker;
    readonly Tensor<float> _input;

    public ModnetLabModel(Shader composite)
        : base("MODNet (webcam)", "Apache 2.0", "matting 512×288", composite, W, H,
               new Vector4(PersonCompositor.RefineParams.x, PersonCompositor.RefineParams.y, 0f, 1f))
    {
        var asset = LoadModel("MODNet.onnx");
        if (asset == null) { Error = "falta Models/MODNet.onnx"; return; }
        _worker = new Worker(ModelLoader.Load(asset), Backend);
        _input = new Tensor<float>(new TensorShape(1, 3, H, W));
    }

    protected override void Infer()
    {
        Command.ToTensor(Guide, _input);
        Command.ScheduleWorker(_worker, _input);
        Command.RenderToTexture(_worker.PeekOutput() as Tensor<float>, Raw);
    }

    public override void Dispose()
    {
        base.Dispose();
        _worker?.Dispose();
        _input?.Dispose();
    }
}

/// <summary>
/// Robust Video Matting, MobileNetV3: recibe el fotograma entero (1280×720), lo reduce por dentro a
/// 512×288 y devuelve el alfa a 1280×720 con su propio filtro guiado, así que no hace falta afinarlo.
/// Recuerda los fotogramas anteriores (cuatro tensores de memoria que salen y vuelven a entrar): por
/// eso el borde no tiembla sin mezclar nada. Dos workers que se turnan, porque la salida de uno es
/// la entrada del otro (la de un worker se sobrescribe cuando vuelve a ejecutarse).
/// </summary>
public sealed class RvmLabModel : LabModel
{
    readonly Worker[] _workers = new Worker[2];
    readonly Tensor<float> _src;
    readonly Tensor<float>[] _zeros = new Tensor<float>[4];
    int _turn;
    bool _hasMemory;

    public RvmLabModel(Shader composite)
        : base("Robust Video Matting", "GPL-3.0", "matting de vídeo, 1280×720 (por dentro 512×288)", composite)
    {
        var asset = LoadModel("RVM.onnx");
        if (asset == null) { Error = "falta Models/RVM.onnx"; return; }
        var model = ModelLoader.Load(asset);
        _workers[0] = new Worker(model, Backend);
        _workers[1] = new Worker(model, Backend);
        _src = new Tensor<float>(new TensorShape(1, 3, FrameHeight, FrameWidth));
        for (int i = 0; i < 4; i++)
        {
            string name = $"r{i + 1}i";
            var input = model.inputs.Find(x => x.name == name);
            if (input.name != name) { Error = $"RVM.onnx no tiene la entrada {name}"; return; }
            _zeros[i] = new Tensor<float>(input.shape.ToTensorShape());
        }
    }

    protected override void Schedule(RenderTexture frame)
    {
        var worker = _workers[_turn];
        var previous = _workers[1 - _turn];
        Command.ToTensor(frame, _src);
        worker.SetInput("src", _src);
        for (int i = 0; i < 4; i++)
            worker.SetInput($"r{i + 1}i", _hasMemory ? previous.PeekOutput($"r{i + 1}o") : _zeros[i]);
        Command.ScheduleWorker(worker);
        Command.RenderToTexture(worker.PeekOutput("pha") as Tensor<float>, Matte);
        _turn = 1 - _turn;
        _hasMemory = true;
    }

    public override void Reset() => _hasMemory = false;

    public override void Dispose()
    {
        base.Dispose();
        foreach (var w in _workers) w?.Dispose();
        _src?.Dispose();
        foreach (var z in _zeros) z?.Dispose();
    }
}
