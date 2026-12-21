using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fondo negro de toda la ventana, debajo de la imagen de la escena (Preview Canvas, orden 0). Ninguna cámara pinta
/// en la pantalla (la de la escena pinta en una textura), así que nadie la borra: si la ventana no es 16:9, en las
/// franjas de los lados quedaban los restos de fotogramas viejos (el catálogo plegado del editor, avisos…).
/// </summary>
// Solo crea un objeto al arrancar: no hay estado que limpiar.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class WindowBackdrop
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var go = new GameObject(nameof(WindowBackdrop));
        Object.DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -100;
        var fill = new GameObject("Negro", typeof(RectTransform));
        var rect = (RectTransform)fill.transform;
        rect.SetParent(go.transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = fill.AddComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
    }
}
