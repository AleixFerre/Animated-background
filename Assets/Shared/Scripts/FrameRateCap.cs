using UnityEngine;

// Teams sends at most 30 fps; rendering more only heats up the GPU during the call.
// IdleMode drops to a few frames per second while nobody uses the virtual camera.
// The scene editor is the exception: orbiting, flying and dragging handles at 30 fps feels choppy,
// so while editing it renders at the screen's refresh rate (the virtual camera still gets its frames).
public class FrameRateCap : MonoBehaviour
{
    [SerializeField] int targetFrameRate = 30;

    // While editing: the screen's refresh rate, within these limits (60 if Windows doesn't say).
    const int EditorMin = 30, EditorMax = 240, EditorFallback = 60;

    /// <summary>Frame rate while rendering (the one of the loaded scene).</summary>
    public static int Target { get; private set; } = 30;

    /// <summary>The frame rate to use now: the screen's in the scene editor, <see cref="Target"/> otherwise.</summary>
    public static int Current => SceneSwitcher.InEditor ? ScreenRate : Target;

    static int ScreenRate
    {
        get
        {
            double hz = Screen.currentResolution.refreshRateRatio.value;
            return hz > 1.0 ? Mathf.Clamp(Mathf.RoundToInt((float)hz), EditorMin, EditorMax) : EditorFallback;
        }
    }

    void Awake()
    {
        QualitySettings.vSyncCount = 0;
        Target = targetFrameRate;
        if (IdleMode.Rendering) Application.targetFrameRate = Current;
    }
}
