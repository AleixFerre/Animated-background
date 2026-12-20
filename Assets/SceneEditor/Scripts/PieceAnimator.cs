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
    }
}
