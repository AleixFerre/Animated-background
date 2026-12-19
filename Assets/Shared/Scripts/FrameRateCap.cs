using UnityEngine;

// Teams sends at most 30 fps; rendering more only heats up the GPU during the call.
public class FrameRateCap : MonoBehaviour
{
    [SerializeField] int targetFrameRate = 30;

    void Awake()
    {
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate;
    }
}
