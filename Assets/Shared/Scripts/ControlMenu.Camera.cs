using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// La sección Cámara del estudio (ver ControlMenu.cs): a la izquierda las webcams del ordenador (las da Unity al
// momento) y la persona de prueba, con una línea que dice si la elegida da imagen; a la derecha la imagen que sale por
// la cámara virtual y "Mostrar a la persona" (tecla P).
public sealed partial class ControlMenu
{
    static readonly Color SelectedRow = new Color32(0x1F, 0x2A, 0x27, 0xFF);

    RectTransform _cameraList;
    Text _cameraStatus;
    RawImage _cameraPicture;
    (Image frame, Text label) _showPersonButton;
    string[] _cameras = Array.Empty<string>();
    readonly List<(Image frame, Image dot, string name)> _cameraRows = new(); // name null: persona de prueba
    // Lo que dice la línea de estado, para traducirla otra vez si cambia el idioma.
    string _statusKey;
    object _statusArg;

    void BuildCamera(RectTransform root)
    {
        SectionHeader(root, () => UiText.Get("nav.camera"), () => UiText.Get("camera.subtitle"));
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

        // Derecha: lo que sale y la persona.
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

        var person = new GameObject("Persona", typeof(RectTransform)).GetComponent<RectTransform>();
        person.SetParent(right, false);
        person.anchorMin = Vector2.zero;
        person.anchorMax = new Vector2(1f, 0f);
        person.pivot = new Vector2(0.5f, 0f);
        person.offsetMin = Vector2.zero;
        person.offsetMax = new Vector2(0f, 58f);
        var controls = SettingRow(person, () => UiText.Get("camera.show_person"), () => UiText.Get("camera.show_person_hint"));
        _showPersonButton = RowButton(controls, "", TogglePersonSetting, color: ButtonColor);
    }

    void OpenCamera()
    {
        RefreshCameras();
        RefreshShowPerson();
    }

    void UpdateCamera()
    {
        var output = Supersampler.LiveOutput;
        if (_cameraPicture.texture != output) _cameraPicture.texture = output;
        _cameraPicture.color = output != null ? Color.white : Background;
        if (_personShown != PersonCompositor.Visible) RefreshShowPerson();
    }

    void CameraLanguageChanged()
    {
        SetStatus(_statusKey, _statusArg);
        RebuildCameraRows();
        RefreshShowPerson();
    }

    void TogglePersonSetting()
    {
        PersonCompositor.Visible = !PersonCompositor.Visible;
        RefreshShowPerson();
    }

    void RefreshShowPerson()
    {
        _personShown = PersonCompositor.Visible;
        SetButtonText(_showPersonButton, UiText.Get(_personShown ? "settings.on" : "settings.off"));
        Paint(_showPersonButton.frame, _showPersonButton.label, _personShown, ButtonColor);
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
        if (_cameras.Length == 0 && !PersonCompositor.UsingTestPerson) SetStatus("camera.none");
        else if (PersonCompositor.CameraFailed && !PersonCompositor.UsingTestPerson) SetStatus("camera.open_failed", PersonCompositor.CameraName);
        else SetStatus("camera.ready");
    }

    void RebuildCameraRows()
    {
        foreach (Transform child in _cameraList) Destroy(child.gameObject);
        _cameraRows.Clear();
        foreach (var name in _cameras)
        {
            var captured = name;
            CameraRow(name, null, () => PickCamera(captured), name);
        }
        CameraRow(UiText.Get("camera.test_person"), UiText.Get("camera.test_person_hint"), PickTestPerson, null);
        RefreshCameraSelection();
    }

    // Una fila de la lista: un punto (lleno si es la elegida), el nombre y, si hay, una explicación a la derecha.
    void CameraRow(string text, string hint, UnityEngine.Events.UnityAction onClick, string name)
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
        if (hint != null)
        {
            var note = Label(row, hint, 11, TextAnchor.MiddleRight, Muted);
            note.rectTransform.offsetMax = new Vector2(-12f, 0f);
        }
        _cameraRows.Add((row.GetComponent<Image>(), dotImage, name));
    }

    void RefreshCameraSelection()
    {
        bool test = PersonCompositor.UsingTestPerson;
        string current = PersonCompositor.CameraName;
        foreach (var (frame, dot, name) in _cameraRows)
        {
            bool on = name == null ? test : !test && name == current;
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

    void PickCamera(string name)
    {
        PersonCompositor.UseCamera(name);
        RefreshCameraStatus();
        RefreshCameraSelection();
    }
}
