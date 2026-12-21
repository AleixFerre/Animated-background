using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// La sección Cámara del estudio (ver ControlMenu.cs): a la izquierda de dónde sale la persona: las webcams del
// ordenador (las da Unity al momento), la persona de prueba y "Sin cámara" (solo el fondo: la webcam se cierra), con
// una línea que avisa si no hay cámara o la elegida no da imagen; a la derecha, la imagen que sale por la cámara
// virtual.
public sealed partial class ControlMenu
{
    static readonly Color SelectedRow = new Color32(0x1F, 0x2A, 0x27, 0xFF);

    RectTransform _cameraList;
    Text _cameraStatus;
    RawImage _cameraPicture;
    string[] _cameras = Array.Empty<string>();
    // La fuente de cada fila: una webcam, la persona de prueba o ninguna.
    enum Source { Webcam, TestPerson, None }
    readonly List<(Image frame, Image dot, Source source, string name)> _cameraRows = new();
    // Lo que dice la línea de estado, para traducirla otra vez si cambia el idioma.
    string _statusKey;
    object _statusArg;

    void BuildCamera(RectTransform root)
    {
        SectionHeader(root, () => UiText.Get("nav.camera"));
        float top = HeaderHeight + 10f;

        // Izquierda: de dónde sale la persona.
        var left = Fill(root, "Webcam", top, 0f);
        left.anchorMax = new Vector2(0.47f, 1f);
        left.gameObject.AddComponent<Image>().color = Raised;
        var eyebrow = Strip(left, "Encabezado", 14f, 14f);
        eyebrow.offsetMin = new Vector2(16f, eyebrow.offsetMin.y);
        eyebrow.offsetMax = new Vector2(-16f, eyebrow.offsetMax.y);
        Eyebrow(eyebrow, () => UiText.Get("camera.source"));
        var list = Fill(left, "Lista", 38f, 64f);
        list.offsetMin = new Vector2(12f, list.offsetMin.y);
        list.offsetMax = new Vector2(-12f, list.offsetMax.y);
        (_, _cameraList) = ScrollList(list, "Cámaras");
        var status = new GameObject("Estado", typeof(RectTransform)).GetComponent<RectTransform>();
        status.SetParent(left, false);
        status.anchorMin = Vector2.zero;
        status.anchorMax = new Vector2(1f, 0f);
        status.pivot = new Vector2(0.5f, 0f);
        status.offsetMin = new Vector2(12f, 10f);
        status.offsetMax = new Vector2(-12f, 56f);
        _cameraStatus = Label(status, "", 11, TextAnchor.LowerLeft, Muted);
        _cameraStatus.horizontalOverflow = HorizontalWrapMode.Wrap;

        // Derecha: lo que sale por la cámara virtual.
        var right = Fill(root, "Imagen", top, 0f);
        right.anchorMin = new Vector2(0.5f, 0f);
        var preview = Box("En directo", right, Background);
        preview.anchorMin = new Vector2(0f, 1f);
        preview.anchorMax = Vector2.one;
        preview.pivot = new Vector2(0.5f, 1f);
        preview.offsetMin = preview.offsetMax = Vector2.zero;
        var fitter = preview.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
        fitter.aspectRatio = 16f / 9f;
        _cameraPicture = LivePicture(preview);
    }

    void OpenCamera() => RefreshCameras();

    void UpdateCamera()
    {
        var output = Supersampler.LiveOutput;
        if (_cameraPicture.texture != output) _cameraPicture.texture = output;
        _cameraPicture.color = output != null ? Color.white : Background;
    }

    void CameraLanguageChanged()
    {
        SetStatus(_statusKey, _statusArg);
        RebuildCameraRows();
    }

    void SetStatus(string key, object arg = null)
    {
        _statusKey = key;
        _statusArg = arg;
        _cameraStatus.text = key == null ? "" : arg == null ? UiText.Get(key) : UiText.Get(key, arg);
    }

    void RefreshCameras()
    {
        _cameras = PersonCompositor.Cameras();
        RefreshCameraStatus();
        RebuildCameraRows();
    }

    void RefreshCameraStatus()
    {
        bool webcam = !PersonCompositor.UsingTestPerson && !PersonCompositor.UsingNoCamera;
        if (_cameras.Length == 0 && webcam) SetStatus("camera.none");
        else if (PersonCompositor.CameraFailed && webcam) SetStatus("camera.open_failed", PersonCompositor.CameraName);
        else SetStatus(null); // todo bien: nada que decir
    }

    void RebuildCameraRows()
    {
        foreach (Transform child in _cameraList) Destroy(child.gameObject);
        _cameraRows.Clear();
        foreach (var name in _cameras)
        {
            var captured = name;
            CameraRow(name, () => PickCamera(captured), Source.Webcam, name);
        }
        CameraRow(UiText.Get("camera.test_person"), PickTestPerson, Source.TestPerson, null);
        CameraRow(UiText.Get("library.no_camera"), PickNoCamera, Source.None, null);
        RefreshCameraSelection();
    }

    // Una fila de la lista: un punto (lleno si es la elegida) y el nombre.
    void CameraRow(string text, UnityEngine.Events.UnityAction onClick, Source source, string name)
    {
        var row = Box(text, _cameraList, Surface);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
        AddButton(row.gameObject, onClick);
        var dot = Box("Punto", row, ButtonColor);
        Place(dot, new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(10f, 10f));
        var dotImage = dot.GetComponent<Image>();
        dotImage.raycastTarget = false;
        var label = Label(row, text, 13, TextAnchor.MiddleLeft, TextColor, strong: true);
        label.supportRichText = false; // nombres de dispositivos
        label.rectTransform.offsetMin = new Vector2(34f, 0f);
        _cameraRows.Add((row.GetComponent<Image>(), dotImage, source, name));
    }

    void RefreshCameraSelection()
    {
        var chosen = PersonCompositor.UsingNoCamera ? Source.None : PersonCompositor.UsingTestPerson ? Source.TestPerson : Source.Webcam;
        string current = PersonCompositor.CameraName;
        foreach (var (frame, dot, source, name) in _cameraRows)
        {
            bool on = source == chosen && (source != Source.Webcam || name == current);
            frame.color = on ? SelectedRow : Surface;
            dot.color = on ? Accent : ButtonColor;
        }
    }

    void PickTestPerson()
    {
        PersonCompositor.UseTestPerson(true);
        RefreshCameraStatus();
        RefreshCameraSelection();
    }

    void PickNoCamera()
    {
        PersonCompositor.UseNoCamera();
        RefreshCameraStatus();
        RefreshCameraSelection();
    }

    void PickCamera(string name)
    {
        PersonCompositor.UseCamera(name);
        RefreshCameraStatus();
        RefreshCameraSelection();
    }
}
