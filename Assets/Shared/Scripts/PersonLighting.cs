using UnityEngine;

/// <summary>
/// Ajustes de cómo se ilumina a la persona en esta escena (ver <see cref="PersonCompositor"/>).
/// Opcional: sin él se usan los valores por defecto. Va en cualquier objeto de la escena; el
/// builder de cada escena lo añade a "Rendering" con valores pensados para esa luz.
/// </summary>
public class PersonLighting : MonoBehaviour
{
    [Tooltip("Luz principal. Vacío: RenderSettings.sun o, si no, la direccional más intensa.")]
    public Light keyLight;

    [Header("Color general")]
    [Tooltip("Cuánto se acerca el balance de blancos de la cámara al color medio de la escena.")]
    [Range(0, 1)] public float whiteBalance = 0.45f;
    [Tooltip("Cuánto sigue la exposición al brillo de la escena (limitada a exposureRange).")]
    [Range(0, 1)] public float exposure = 0.5f;
    [Tooltip("Brillo medio de escena que deja la cámara tal cual.")]
    public float exposureReference = 0.3f;
    public Vector2 exposureRange = new(0.7f, 1.15f);

    [Header("Volumen (normal estimada a partir del recorte)")]
    [Tooltip("Cuánto oscurece el lado contrario a la luz principal.")]
    [Range(0, 1)] public float keyShading = 0.35f;
    [Tooltip("Cuánto tiñe cada lado con el color de la escena que tiene en esa dirección.")]
    [Range(0, 1)] public float environmentTint = 0.4f;
    [Tooltip("Luz de borde del color de la luz principal, en el lado por donde entra.")]
    [Range(0, 2)] public float rim = 0.5f;
    [Tooltip("Fondo desenfocado que se cuela en el contorno, para que no parezca recortado.")]
    [Range(0, 1)] public float lightWrap = 0.5f;
}
