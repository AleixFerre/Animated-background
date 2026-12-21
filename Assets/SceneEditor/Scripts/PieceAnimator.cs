using UnityEngine;

/// <summary>
/// Mueve una pieza de una escena del editor según sus animaciones del catálogo (<see cref="PieceAnimations"/>).
/// Va en un objeto intermedio, entre el de la pieza (posición, giro y tamaño del documento) y el modelo, así que
/// los controles del editor siguen moviendo la pieza mientras se anima. Lee las animaciones del propio
/// <see cref="ScenePiece"/>: un cambio en el editor se ve al momento.
/// </summary>
// Paused lo pone a false ResetStatics en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class PieceAnimator : MonoBehaviour
{
    /// <summary>En pausa, todas las piezas quedan quietas en su sitio (botón del editor).</summary>
    public static bool Paused;

    ScenePiece _piece;
    // La luz de "anim/light": se crea la primera vez que hace falta y se apaga si se quita la animación.
    Light _light;

    public void Show(ScenePiece piece) => _piece = piece;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Paused = false;

    void LateUpdate()
    {
        var offset = Vector3.zero;
        var rotation = Quaternion.identity;
        float scale = 1f;
        if (_piece != null && !Paused)
        {
            double time = Time.timeAsDouble;
            foreach (var anim in _piece.anims) PieceAnimations.Evaluate(anim, time, ref offset, ref rotation, ref scale);
        }
        // El desplazamiento va en metros: el objeto de la pieza está escalado.
        float holderScale = Mathf.Max(transform.parent != null ? transform.parent.localScale.x : 1f, 1e-4f);
        transform.SetLocalPositionAndRotation(offset / holderScale, rotation);
        transform.localScale = Vector3.one * scale;
        UpdateLight();
    }

    void UpdateLight()
    {
        var anim = _piece?.anims.Find(a => a.id == "anim/light");
        if (anim == null)
        {
            if (_light != null) _light.enabled = false;
            return;
        }
        if (_light == null) _light = CreateLight();
        PieceAnimations.LightAt(anim, Time.timeAsDouble, Paused, out float intensity, out float range, out var color);
        _light.enabled = intensity > 0f;
        _light.intensity = intensity;
        _light.range = range; // en metros del mundo: el alcance de una luz no se escala con su objeto
        _light.color = color;
    }

    // Una luz puntual sin sombras, en el centro del modelo y a un 70 % de su altura (donde suele estar la bombilla
    // o la llama).
    Light CreateLight()
    {
        var bounds = new Bounds(transform.position, Vector3.zero);
        bool any = false;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (any) bounds.Encapsulate(r.bounds);
            else bounds = r.bounds;
            any = true;
        }
        var point = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.7f, bounds.center.z);
        var holder = new GameObject("Luz");
        holder.transform.SetParent(transform, false);
        holder.transform.position = point;
        var light = holder.AddComponent<Light>();
        light.type = LightType.Point;
        light.shadows = LightShadows.None;
        return light;
    }
}
