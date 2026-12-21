using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Ahorro cuando nadie mira: si ninguna aplicación usa la cámara virtual
/// (<see cref="VirtualCamera.HasConsumer"/>) y la ventana del programa no está delante, no se dibuja
/// nada (ni la escena, ni la persona, ni se lee la GPU), se suelta la webcam (se apaga su luz, ver
/// <see cref="PersonCompositor"/>) y el programa solo da 5 vueltas por segundo para ver si alguien
/// abre la cámara. Cuando alguien la abre vuelve a dibujar a 30 fps en unas décimas de segundo.
///
/// Se crea solo al arrancar, como <see cref="SceneSwitcher"/>. En el Editor siempre dibuja.
/// </summary>
// _rendering lo pone el propio componente en cada fotograma.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class IdleMode : MonoBehaviour
{
    const int IdleFrameRate = 5; // vueltas por segundo en reposo: cada cuánto se mira si alguien abre la cámara
    const int NoRendering = 100000; // en reposo, un fotograma dibujado de cada tantos (a 5 fps, uno cada ~5 h)

    /// <summary>
    /// La regla, en un solo sitio: se dibuja si alguna aplicación usa la cámara virtual o si la ventana
    /// está delante (para ver la vista previa y elegir escena en el menú). Una ventana minimizada no
    /// tiene el foco.
    /// </summary>
    static bool ShouldRender => Application.isEditor || VirtualCamera.HasConsumer || Application.isFocused;

    static bool _rendering = true;

    /// <summary>Se está dibujando (false: en reposo, sin nadie mirando).</summary>
    public static bool Rendering => _rendering;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<IdleMode>() != null) return;
        var go = new GameObject(nameof(IdleMode));
        DontDestroyOnLoad(go);
        go.AddComponent<IdleMode>();
    }

    void Update()
    {
        bool render = ShouldRender;
        int frameRate = render ? FrameRateCap.Current : IdleFrameRate;
        if (Application.targetFrameRate != frameRate) Application.targetFrameRate = frameRate;
        if (render == _rendering) return;
        _rendering = render;
        OnDemandRendering.renderFrameInterval = render ? 1 : NoRendering;
        Debug.Log(render ? "IdleMode: alguien mira, se vuelve a dibujar" : "IdleMode: nadie mira, en reposo");
    }

    void OnDestroy()
    {
        _rendering = true;
        OnDemandRendering.renderFrameInterval = 1;
    }
}
