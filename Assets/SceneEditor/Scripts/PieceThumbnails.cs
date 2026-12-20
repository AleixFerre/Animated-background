using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Las miniaturas de las piezas del catálogo para el panel del editor (<see cref="SceneEditorController"/>). Se
/// hacen en el propio programa al abrir el editor, así siempre son las piezas de esta versión y no hay imágenes
/// que mantener: una pieza por fotograma, con una cámara propia que solo ve la capa <see cref="Layer"/> y está lejos
/// de la escena, con la luz de la escena. Cada miniatura es una RenderTexture que ya está en su botón desde el
/// principio y se llena cuando le toca. No sale nada por la cámara virtual: la cámara de la escena no ve esa capa.
/// </summary>
public sealed class PieceThumbnails : MonoBehaviour
{
    public const int Width = 192, Height = 144;
    // Una capa que no usa nadie (ProjectSettings/TagManager: de la 6 en adelante están libres).
    const int Layer = 31;
    const float FieldOfView = 30f;
    // Lo que ocupa la pieza en la miniatura, como mucho, después de ajustarla.
    const float Fill = 0.86f;
    // Cuánto puede cambiar un píxel de fondo negro a fondo blanco (sumando rojo, verde y azul, de 0 a 765) para que
    // cuente como pieza: lo que tapa al menos tres cuartos del fondo (el brillo alrededor del sol y de la luna no).
    const int SeeThrough = 190;
    // Como mucho, cuántas veces más alta que ancha se enseña una pieza.
    const float MaxTall = 2.2f;
    Texture2D _readback;
    RenderTexture _scratch;
    static readonly Vector3 Stage = new(0f, -20000f, 0f);
    static readonly Color Backdrop = new Color32(0x26, 0x29, 0x31, 0xFF);

    readonly Dictionary<string, RenderTexture> _textures = new();
    PieceCatalog _catalog;
    Camera _camera;

    /// <summary>Empieza a hacerlas. Las texturas están ya (en el color de fondo) y se van llenando.</summary>
    public static PieceThumbnails Create(Transform parent, PieceCatalog catalog)
    {
        var go = new GameObject("Miniaturas de piezas");
        go.transform.SetParent(parent, false);
        var thumbnails = go.AddComponent<PieceThumbnails>();
        thumbnails._catalog = catalog;
        foreach (var piece in catalog.pieces)
        {
            var texture = new RenderTexture(Width, Height, 24) { name = "Miniatura " + piece.id, antiAliasing = 4 };
            texture.Create();
            Clear(texture);
            thumbnails._textures[piece.id] = texture;
        }
        return thumbnails;
    }

    public Texture Get(string id) => _textures.TryGetValue(id, out var texture) ? texture : null;

    void Start()
    {
        var cameraObject = new GameObject("Cámara de miniaturas");
        cameraObject.transform.SetParent(transform, false);
        _camera = cameraObject.AddComponent<Camera>();
        _camera.cullingMask = 1 << Layer;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = Backdrop;
        _camera.fieldOfView = FieldOfView;
        _camera.aspect = (float)Width / Height;
        _camera.enabled = false;
        var data = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        _scratch = new RenderTexture(Width, Height, 24) { name = "Miniatura de prueba", antiAliasing = 4 };
        _scratch.Create();
        StartCoroutine(Render());
    }

    IEnumerator Render()
    {
        foreach (var piece in _catalog.pieces)
        {
            if (piece.prefab == null || !_textures.TryGetValue(piece.id, out var target)) continue;
            var model = Instantiate(piece.prefab, Stage, Quaternion.Euler(piece.rotation));
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            // Primero holgada, sobre negro y sobre blanco, para ver qué ocupa de verdad en la imagen (las cajas de las
            // mallas sobran mucho en piezas redondeadas, como las islas); luego ajustada y con el fondo de verdad.
            // La cámara está apagada y se pinta a mano (Render() pinta en el acto): con WaitForEndOfFrame, en el
            // Editor todo se paraba si la vista Game no estaba a la vista.
            _camera.fieldOfView = FieldOfView; // la anterior la dejó cerrada
            Frame(model);
            _camera.targetTexture = _scratch; // estas dos no se ven en el panel
            _camera.backgroundColor = Color.black;
            _camera.Render();
            var onBlack = Read(_scratch);
            _camera.backgroundColor = Color.white;
            _camera.Render();
            Tighten(onBlack, Read(_scratch));
            _camera.targetTexture = target;
            _camera.backgroundColor = Backdrop;
            _camera.Render();
            DestroyImmediate(model); // que no lo vea la siguiente
            yield return null; // una pieza por fotograma
        }
        _camera.targetTexture = null;
        Destroy(_camera.gameObject);
        Release(ref _scratch);
    }

    // La cámara mirando la pieza de tres cuartos y un poco desde arriba, a la distancia justa para que quepan las
    // esquinas de las cajas de sus mallas (una esfera alrededor dejaría pequeñas las piezas anchas, como las islas).
    void Frame(GameObject model)
    {
        var renderers = model.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer or SkinnedMeshRenderer).ToArray();
        var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(Stage, Vector3.one);
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);

        var rotation = Quaternion.Euler(14f, -28f, 0f);
        Vector3 forward = rotation * Vector3.forward, right = rotation * Vector3.right, up = rotation * Vector3.up;
        float tanV = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * Width / Height;
        float distance = 0.01f, depth = 0f;
        foreach (var r in renderers)
        {
            var b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                var offset = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)) - bounds.center;
                float z = Vector3.Dot(offset, forward);
                distance = Mathf.Max(distance, Mathf.Abs(Vector3.Dot(offset, right)) / tanH - z, Mathf.Abs(Vector3.Dot(offset, up)) / tanV - z);
                depth = Mathf.Max(depth, Mathf.Abs(z));
            }
        }
        distance *= 1.1f; // un poco de aire alrededor
        _camera.transform.SetPositionAndRotation(bounds.center - forward * distance, rotation);
        _camera.nearClipPlane = Mathf.Max(0.01f, (distance - depth) * 0.5f);
        _camera.farClipPlane = distance + depth * 2f + 1f;
    }

    Color32[] Read(RenderTexture target)
    {
        if (_readback == null) _readback = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        _readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
        RenderTexture.active = previous;
        return _readback.GetPixels32();
    }

    // Mira dónde quedó la pieza en la imagen y gira y cierra la cámara para que esa zona quede centrada y llene la
    // miniatura. Es pieza lo que sale casi igual sobre negro que sobre blanco: lo opaco, sea del color que sea (las
    // torres son casi del color del fondo), y no lo muy transparente ni los brillos (el halo del sol es enorme y
    // dejaría el sol en un punto).
    void Tighten(Color32[] onBlack, Color32[] onWhite)
    {
        int minX = Width, minY = Height, maxX = -1, maxY = -1;
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            Color32 b = onBlack[y * Width + x], w = onWhite[y * Width + x];
            if (w.r - b.r + w.g - b.g + w.b - b.b > SeeThrough) continue;
            minX = Mathf.Min(minX, x);
            maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y);
            maxY = Mathf.Max(maxY, y);
        }
        if (maxX < 0) return; // no se ve nada: se queda como está

        // Del recuadro en píxeles a la cámara: mirar a su centro y cerrar el campo de visión hasta que llene Fill.
        float tanV = Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * Width / Height;
        float Ndc(float pixel, int size) => (pixel + 0.5f) / size * 2f - 1f;
        float left = Ndc(minX, Width) * tanH, right = Ndc(maxX, Width) * tanH;
        float bottom = Ndc(minY, Height) * tanV, top = Ndc(maxY, Height) * tanV;
        // Las piezas muy altas y finas (las torres de la ciudad) serían una raya: se ve la parte de arriba.
        bottom = Mathf.Max(bottom, top - (right - left) * MaxTall);
        var direction = _camera.transform.rotation * new Vector3((left + right) * 0.5f, (bottom + top) * 0.5f, 1f);
        _camera.transform.rotation = Quaternion.LookRotation(direction, _camera.transform.up);
        float halfHeight = Mathf.Max((top - bottom) * 0.5f, (right - left) * 0.5f * Height / Width) / Fill;
        _camera.fieldOfView = Mathf.Clamp(2f * Mathf.Atan(halfHeight) * Mathf.Rad2Deg, 2f, FieldOfView);
    }

    static void Clear(RenderTexture texture)
    {
        var previous = RenderTexture.active;
        RenderTexture.active = texture;
        GL.Clear(true, true, Backdrop);
        RenderTexture.active = previous;
    }

    void OnDestroy()
    {
        foreach (var texture in _textures.Values)
        {
            texture.Release();
            Destroy(texture);
        }
        _textures.Clear();
        if (_readback != null) Destroy(_readback);
        Release(ref _scratch);
    }

    static void Release(ref RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
        texture = null;
    }
}
