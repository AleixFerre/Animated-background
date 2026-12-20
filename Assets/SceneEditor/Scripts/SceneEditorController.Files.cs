using System;
using System.IO;
using UnityEngine;

// Exportar e importar la escena como archivo .matte (MattePackage), con el diálogo del sistema (FileDialog).
public sealed partial class SceneEditorController
{
    // Donde se abre el diálogo y donde van los archivos si no hay diálogo.
    static string ScenesFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Matte Studio");

    bool _fileBusy;

    async void Export()
    {
        if (_fileBusy) return;
        _fileBusy = true;
        try
        {
            // Se empaqueta al pulsar: la miniatura es lo que se ve en ese momento.
            var package = MattePackage.Pack(_doc, Thumbnail());
            Directory.CreateDirectory(ScenesFolder);
            string path;
            try
            {
                path = await FileDialog.Save(UiText.Get("editor.export"), ScenesFolder,
                    UiText.Get("editor.default_name") + MattePackage.Extension, MattePackage.Extension, UiText.Get("matte.file_type"));
            }
            catch (NotSupportedException e)
            {
                Debug.LogWarning($"SceneEditor: sin diálogo de archivos ({e.Message}); se guarda en {ScenesFolder}");
                path = FreeName(ScenesFolder, UiText.Get("editor.default_name"));
            }
            if (path == null) return;
            MattePackage.Save(path, package);
            ControlMenu.Toast(UiText.Get("matte.exported", Path.GetFileName(path)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo exportar: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.write_failed"));
        }
        finally
        {
            _fileBusy = false;
        }
    }

    async void Import()
    {
        if (_fileBusy) return;
        _fileBusy = true;
        try
        {
            Directory.CreateDirectory(ScenesFolder);
            string path;
            try
            {
                path = await FileDialog.Open(UiText.Get("editor.import"), ScenesFolder, MattePackage.Extension, UiText.Get("matte.file_type"));
            }
            catch (NotSupportedException e)
            {
                Debug.LogWarning($"SceneEditor: sin diálogo de archivos ({e.Message})");
                ControlMenu.Toast(UiText.Get("matte.no_dialog"));
                return;
            }
            if (path == null || this == null) return; // cancelado, o se salió del editor mientras tanto
            Open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"SceneEditor: no se pudo leer el archivo: {e.Message}");
            ControlMenu.Toast(UiText.Get("matte.read_failed"));
        }
        finally
        {
            _fileBusy = false;
        }
    }

    // La escena del archivo pasa a ser la del editor (se puede deshacer).
    void Open(string path)
    {
        try
        {
            var (doc, _) = MattePackage.Load(path, id => catalog != null && catalog.Find(id) != null);
            _dragging = false;
            _gizmo.EndDrag();
            Remember(_doc.ToJson());
            _doc = doc;
            Rebuild();
            ApplyCamera();
            Changed();
            ControlMenu.Toast(UiText.Get("matte.imported"));
        }
        catch (MattePackage.LoadError e)
        {
            Debug.LogWarning($"SceneEditor: '{Path.GetFileName(path)}' no se acepta: {e.Message}");
            ControlMenu.Toast(UiText.Get(e.UiKey));
        }
    }

    static string FreeName(string folder, string name)
    {
        var path = Path.Combine(folder, name + MattePackage.Extension);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} {i}{MattePackage.Extension}");
        return path;
    }

    // La miniatura del .matte: la imagen de la cámara de la escena reducida a 480×270. Sale de la textura en la
    // que pinta la cámara (la del Supersampler), que no lleva ni la persona ni nada del panel: esas se ponen
    // después, en la imagen de salida.
    byte[] Thumbnail()
    {
        var source = viewCamera.targetTexture;
        if (source == null) throw new IOException("la cámara no pinta en una textura");
        var descriptor = source.descriptor;
        descriptor.msaaSamples = 1;
        descriptor.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
        descriptor.useMipMap = false;
        descriptor.autoGenerateMips = false;

        // A la mitad cada vez (cada paso promedia 2×2 píxeles) y el último, al tamaño justo.
        RenderTexture current = null;
        Texture from = source;
        int width = source.width, height = source.height;
        do
        {
            width = Mathf.Max(width / 2, MattePackage.ThumbnailWidth);
            height = Mathf.Max(height / 2, MattePackage.ThumbnailHeight);
            descriptor.width = width;
            descriptor.height = height;
            var next = RenderTexture.GetTemporary(descriptor);
            next.filterMode = FilterMode.Bilinear;
            Graphics.Blit(from, next);
            if (current != null) RenderTexture.ReleaseTemporary(current);
            current = next;
            from = next;
        } while (width > MattePackage.ThumbnailWidth || height > MattePackage.ThumbnailHeight);

        var previous = RenderTexture.active;
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = current;
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            return image.EncodeToPNG();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(current);
            Destroy(image);
        }
    }
}
