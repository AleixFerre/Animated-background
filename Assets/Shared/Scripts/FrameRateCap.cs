using UnityEngine;

// Teams sends at most 30 fps; rendering more only heats up the GPU during the call.
// IdleMode drops to a few frames per second while nobody uses the virtual camera.
public class FrameRateCap : MonoBehaviour
{
    [SerializeField] int targetFrameRate = 30;

    /// <summary>Frame rate while rendering (the one of the loaded scene).</summary>
    public static int Target { get; private set; } = 30;

    void Awake()
    {
        QualitySettings.vSyncCount = 0;
        Target = targetFrameRate;
        if (IdleMode.Rendering) Application.targetFrameRate = targetFrameRate;
    }
}
