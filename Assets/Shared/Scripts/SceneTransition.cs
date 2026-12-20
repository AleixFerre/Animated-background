using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fundido rápido entre escenas, hecho en la propia RenderTexture que sale por la cámara virtual
/// (así se ve en la videollamada, no solo en la ventana).
///
/// Mientras la escena nueva carga en segundo plano, cada fotograma de la vieja se copia a una
/// instantánea; en cuanto la nueva está activa, esa última imagen se desvanece encima de ella en
/// <see cref="Duration"/> segundos. Lo llama <see cref="Supersampler"/> justo después de escribir
/// cada fotograma (todas las escenas lo usan) y lo dirige <see cref="SceneSwitcher"/>.
/// </summary>
// Estado reiniciado a mano en ResetState; la textura y el material se reutilizan entre sesiones.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class SceneTransition
{
    public const float DefaultDuration = 0.35f;

    /// <summary>Segundos del fundido (vuelve a <see cref="DefaultDuration"/> en cada arranque).</summary>
    public static float Duration = DefaultDuration;

    enum State { Idle, Capturing, Blending }

    static State _state;
    static RenderTexture _snapshot;
    static bool _hasSnapshot;
    static Material _material;
    static float _progress;
    static int _lastFrame = -1;
    static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    // Sin recarga de dominio al entrar en Play, los estáticos sobreviven entre sesiones.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState()
    {
        _state = State.Idle;
        _hasSnapshot = false;
        Duration = DefaultDuration;
    }

    /// <summary>Empieza a guardar los fotogramas de la escena actual (llamar al lanzar la carga).</summary>
    public static void BeginCapture()
    {
        _state = State.Capturing;
        _hasSnapshot = false;
    }

    /// <summary>La escena nueva ya está activa: funde desde la última imagen de la anterior.</summary>
    public static void BeginBlend()
    {
        _state = _hasSnapshot ? State.Blending : State.Idle;
        _progress = 0f;
        _lastFrame = -1;
    }

    /// <summary>Añade al command buffer lo que toque tras escribir un fotograma en `output`.</summary>
    public static void Process(CommandBuffer command, RenderTexture output)
    {
        if (_state == State.Capturing)
        {
            EnsureSnapshot(output);
            command.Blit(output, _snapshot);
            _hasSnapshot = true;
            return;
        }
        if (_state != State.Blending) return;

        // Avanza una vez por fotograma, y como mucho 1/30 s: el primer fotograma tras la carga
        // suele llegar con un tirón que, si no, se comería el fundido entero.
        // El primer fotograma de la escena nueva todavía muestra la vieja entera.
        if (_lastFrame != Time.frameCount)
        {
            if (_lastFrame >= 0) _progress += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / Duration;
            _lastFrame = Time.frameCount;
        }
        if (_progress >= 1f)
        {
            _state = State.Idle;
            return;
        }

        if (_material == null)
        {
            var shader = Resources.Load<Shader>("SceneCrossfade");
            if (shader == null) { _state = State.Idle; return; }
            _material = new Material(shader) { hideFlags = HideFlags.DontSave };
        }
        _material.SetFloat(AlphaId, 1f - Mathf.SmoothStep(0f, 1f, _progress));
        command.Blit(_snapshot, output, _material);
    }

    static void EnsureSnapshot(RenderTexture output)
    {
        if (_snapshot != null && _snapshot.width == output.width && _snapshot.height == output.height) return;
        if (_snapshot != null) { _snapshot.Release(); Object.Destroy(_snapshot); }
        var descriptor = output.descriptor;
        descriptor.msaaSamples = 1;
        descriptor.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
        descriptor.depthBufferBits = 0;
        descriptor.useMipMap = false;
        descriptor.autoGenerateMips = false;
        // DontSave: que no la descargue el UnloadUnusedAssets de la carga de escena.
        _snapshot = new RenderTexture(descriptor) { name = "Scene Transition Snapshot", hideFlags = HideFlags.DontSave };
        _snapshot.Create();
    }
}
