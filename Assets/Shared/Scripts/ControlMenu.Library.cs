using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// La Biblioteca, la primera sección del estudio (ver ControlMenu.cs):
//   - arriba, lo que sale ahora en la llamada: su imagen en directo, el nombre, anterior / siguiente, mostrar a la
//     persona y la cámara (que lleva a la sección Cámara);
//   - debajo, todos los fondos en una sola rejilla, con filtros: los de Matte Studio, "Mis escenas" (Usar, Editar,
//     Publicar) y los bajados del Workshop (Usar, Actualizar si hay versión nueva, Quitar), y un campo para buscar por
//     nombre.
public sealed partial class ControlMenu
{
    const float NowHeight = 120f;
    const float ConfirmSeconds = 3f;

    enum LibraryFilter { All, Official, Mine, Downloaded }

    LibraryFilter _filter;
    string _libraryQuery = "";
    RectTransform _libraryContent;
    Text _libraryEmpty;
    readonly List<(Image frame, Text label, LibraryFilter filter)> _filterChips = new();
    // Miniaturas de "Mis escenas" y de las bajadas, leídas del disco: se vuelven a leer si el archivo cambia.
    readonly Dictionary<string, (DateTime stamp, Texture2D texture)> _mineThumbnails = new();
    readonly Dictionary<string, (DateTime stamp, Texture2D texture)> _communityThumbnails = new();
    // "Quitar" una bajada pide un segundo clic.
    string _removeArmed;
    float _removeArmedUntil;

    // "Ahora en la llamada"
    RawImage _livePicture;
    RectTransform _onAir;
    Text _liveName;
    GameObject _stepButtons;
    (Image frame, Text label) _personButton, _cameraButton;
    bool _personShown;

    void BuildLibrary(RectTransform root)
    {
        var actions = SectionHeader(root, () => UiText.Get("nav.library"), () => UiText.Get("library.subtitle"));
        LocalizedButton(actions, () => UiText.Get("library.search_workshop"), () => ShowSection(Section.Workshop));
        LocalizedButton(actions, () => "+  " + UiText.Get("menu.new_scene"), NewScene, accent: true);

        NowCard(Strip(root, "Ahora en la llamada", HeaderHeight + 10f, NowHeight));

        float filtersTop = HeaderHeight + 10f + NowHeight + 14f;
        var filters = Strip(root, "Filtros", filtersTop, 26f);
        var chips = Row(filters, "Filtros", TextAnchor.MiddleLeft);
        foreach (LibraryFilter filter in Enum.GetValues(typeof(LibraryFilter)))
        {
            var (frame, label) = RowButton(chips, "", () => SetFilter(filter));
            _filterChips.Add((frame, label, filter));
        }
        var searchBox = new GameObject("Buscar", typeof(RectTransform)).GetComponent<RectTransform>();
        searchBox.SetParent(filters, false);
        Place(searchBox, new Vector2(1f, 0.5f), Vector2.zero, new Vector2(210f, 26f));
        var search = SearchField(searchBox, () => UiText.Get("library.search_hint"), 60);
        search.onValueChanged.AddListener(text =>
        {
            _libraryQuery = text.Trim();
            RebuildLibrary();
        });

        var area = Fill(root, "Fondos", filtersTop + 26f + 12f, 0f);
        (_, _libraryContent) = ScrollGrid(area, "Rejilla");
        var empty = Strip(area, "Vacío", 40f, 60f);
        _libraryEmpty = Label(empty, "", 13, TextAnchor.UpperCenter, Muted);
        _libraryEmpty.horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    // "AHORA EN LA LLAMADA": la imagen que sale por la cámara virtual y lo que se puede hacer con ella.
    void NowCard(RectTransform card)
    {
        card.gameObject.AddComponent<Image>().color = Raised;
        float pictureHeight = NowHeight - 16f, pictureWidth = pictureHeight * 16f / 9f;
        var preview = Box("Imagen", card, Background);
        Place(preview, new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(pictureWidth, pictureHeight));
        _livePicture = LivePicture(preview);
        var onAir = _onAir = Box("En directo", preview, FloatingColor);
        Place(onAir, new Vector2(0f, 1f), new Vector2(6f, -6f), new Vector2(0f, 18f));
        var onAirLabel = Localized(Label(onAir, "", 10, TextAnchor.MiddleCenter, TextColor, strong: true), () => UiText.Get("library.on_air"));
        onAirLabel.rectTransform.offsetMin = new Vector2(14f, 0f);
        FitOnAir();
        onAir.GetComponent<Image>().raycastTarget = false;
        var dot = Box("Punto", onAir, Accent);
        Place(dot, new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(6f, 6f));
        dot.GetComponent<Image>().raycastTarget = false;

        var info = new GameObject("Datos", typeof(RectTransform)).GetComponent<RectTransform>();
        info.SetParent(card, false);
        Stretch(info);
        info.offsetMin = new Vector2(8f + pictureWidth + 18f, 8f);
        info.offsetMax = new Vector2(-14f, -10f);

        Eyebrow(Strip(info, "Encabezado", 0f, 14f), () => UiText.Get("library.now"));
        _liveName = Label(Strip(info, "Nombre", 16f, 24f), "", 18, TextAnchor.MiddleLeft, TextColor, strong: true);
        _liveName.rectTransform.offsetMin = _liveName.rectTransform.offsetMax = Vector2.zero;
        _liveName.supportRichText = false; // títulos de otras personas
        var subtitle = Localized(Label(Strip(info, "Cámara virtual", 40f, 14f), "", 11, TextAnchor.MiddleLeft, Muted),
            () => UiText.Get("library.virtual_camera"));
        subtitle.rectTransform.offsetMin = subtitle.rectTransform.offsetMax = Vector2.zero;

        var buttons = Row(Strip(info, "Botones", 60f, 24f), "Botones", TextAnchor.MiddleLeft);
        var step = new GameObject("Anterior y siguiente", typeof(RectTransform)).GetComponent<RectTransform>();
        step.SetParent(buttons, false);
        var stepRow = step.gameObject.AddComponent<HorizontalLayoutGroup>();
        stepRow.spacing = 6f;
        stepRow.childControlWidth = stepRow.childControlHeight = true;
        stepRow.childForceExpandWidth = false;
        stepRow.childForceExpandHeight = true;
        step.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        LocalizedButton(step, () => "‹  " + UiText.Get("library.previous"), () => SceneSwitcher.Next(-1), color: ButtonColor);
        LocalizedButton(step, () => UiText.Get("library.next") + "  ›", () => SceneSwitcher.Next(+1), color: ButtonColor);
        _stepButtons = step.gameObject;
        _personButton = RowButton(buttons, "", TogglePerson, color: ButtonColor);
        _cameraButton = RowButton(buttons, "", () => ShowSection(Section.Camera), color: ButtonColor);

        var keys = Localized(Label(Strip(info, "Teclas", 90f, 14f), "", 10, TextAnchor.MiddleLeft, Muted), () =>
            $"{KeyHint("← →")}  {UiText.Get("keys.change_scene")}      {KeyHint("P")}  {UiText.Get("keys.toggle_person")}      " +
            $"{KeyHint("Tab")}  {UiText.Get("keys.hide_studio")}");
        keys.rectTransform.offsetMin = keys.rectTransform.offsetMax = Vector2.zero;
    }

    void OpenLibrary()
    {
        RefreshLibrary();
        SyncCommunity(); // el índice firmado: quita las retiradas y marca las que tienen versión nueva
    }

    void RefreshLibrary()
    {
        RefreshLiveInfo();
        RebuildLibrary();
    }

    // La etiqueta "En directo" sigue al texto, que cambia con el idioma (con sitio para el punto).
    void FitOnAir()
    {
        FitToText(_onAir);
        _onAir.sizeDelta += new Vector2(8f, 0f);
    }

    void LibraryLanguageChanged()
    {
        FitOnAir();
        if (_panel.activeSelf) RefreshLibrary();
    }

    void OnMyScenesChanged()
    {
        if (_panel.activeSelf && _section == Section.Library) RebuildLibrary();
    }

    void DestroyLibrary()
    {
        foreach (var (_, texture) in _mineThumbnails.Values) Destroy(texture);
        foreach (var (_, texture) in _communityThumbnails.Values) Destroy(texture);
        _mineThumbnails.Clear();
        _communityThumbnails.Clear();
    }

    // Cada frame con la Biblioteca a la vista: la imagen en directo (la cámara de la escena cambia con la escena) y el
    // botón de la persona, que también cambia con la tecla P.
    void UpdateLibrary()
    {
        var output = Supersampler.LiveOutput;
        if (_livePicture.texture != output) _livePicture.texture = output;
        _livePicture.color = output != null ? Color.white : Background;
        if (_personShown != PersonCompositor.Visible) RefreshPersonButton();
    }

    void RefreshLiveInfo()
    {
        _liveName.text = CurrentSceneTitle();
        _stepButtons.SetActive(!SceneSwitcher.InEditor); // en el editor las flechas mueven la escena, no cambian de fondo
        RefreshPersonButton();
        string camera = PersonCompositor.UsingTestPerson ? UiText.Get("camera.test_person")
            : PersonCompositor.CameraName ?? UiText.Get("library.no_camera");
        SetButtonText(_cameraButton, camera + "  ›");
    }

    static string CurrentSceneTitle()
    {
        if (SceneSwitcher.InEditor || SceneSwitcher.PlayingUserScene)
        {
            string title = SceneSwitcher.UserSceneTitle(SceneSwitcher.UserScene);
            return SceneSwitcher.InEditor ? UiText.Get("library.editing", title) : title;
        }
        int index = SceneManager.GetActiveScene().buildIndex;
        return index >= 0 && index < SceneSwitcher.SceneCount ? SceneSwitcher.DisplayName(index) : "";
    }

    void TogglePerson()
    {
        PersonCompositor.Visible = !PersonCompositor.Visible;
        RefreshPersonButton();
    }

    void RefreshPersonButton()
    {
        _personShown = PersonCompositor.Visible;
        SetButtonText(_personButton, UiText.Get(_personShown ? "library.person_on" : "library.person_off"));
        _personButton.label.color = _personShown ? Accent : TextColor;
    }

    static void SetButtonText((Image frame, Text label) button, string text)
    {
        button.label.text = text;
        button.frame.GetComponent<LayoutElement>().preferredWidth = button.label.preferredWidth + 24f;
    }

    void SetFilter(LibraryFilter filter)
    {
        _filter = filter;
        RebuildLibrary();
    }

    bool Matches(string title) =>
        _libraryQuery.Length == 0 || (title ?? "").IndexOf(_libraryQuery, StringComparison.CurrentCultureIgnoreCase) >= 0;

    // Las tarjetas de la rejilla, según el filtro y la búsqueda.
    void RebuildLibrary()
    {
        foreach (Transform child in _libraryContent) Destroy(child.gameObject);

        int official = SceneSwitcher.SceneCount, mine = MyScenes.All.Count, downloaded = CommunityScenes.All.Count;
        foreach (var (frame, label, filter) in _filterChips)
        {
            string name = filter switch
            {
                LibraryFilter.Official => "Matte Studio",
                LibraryFilter.Mine => UiText.Get("menu.my_scenes"),
                LibraryFilter.Downloaded => UiText.Get("library.downloaded"),
                _ => UiText.Get("library.all"),
            };
            int count = filter switch
            {
                LibraryFilter.Official => official,
                LibraryFilter.Mine => mine,
                LibraryFilter.Downloaded => downloaded,
                _ => official + mine + downloaded,
            };
            SetButtonText((frame, label), $"{name}  {count}");
            Paint(frame, label, filter == _filter);
        }

        string live = SceneSwitcher.PlayingUserScene || SceneSwitcher.InEditor ? SceneSwitcher.UserScene : null;
        int liveIndex = live == null ? SceneManager.GetActiveScene().buildIndex : -1;
        int shown = 0;
        if (_filter is LibraryFilter.All or LibraryFilter.Official)
        {
            for (int i = 0; i < official; i++)
            {
                if (!Matches(SceneSwitcher.DisplayName(i))) continue;
                OfficialCard(i, i == liveIndex);
                shown++;
            }
        }
        var keep = new HashSet<string>();
        foreach (var entry in MyScenes.All)
        {
            keep.Add(entry.id);
            if (_filter is not (LibraryFilter.All or LibraryFilter.Mine) || !Matches(entry.title)) continue;
            MineCard(entry, entry.id == live);
            shown++;
        }
        ForgetThumbnails(_mineThumbnails, keep);
        keep = new HashSet<string>();
        foreach (var entry in CommunityScenes.All)
        {
            keep.Add(entry.id);
            if (_filter is not (LibraryFilter.All or LibraryFilter.Downloaded) || !Matches(entry.title)) continue;
            CommunityCard(entry, entry.id == live);
            shown++;
        }
        ForgetThumbnails(_communityThumbnails, keep);

        _libraryEmpty.text = shown > 0 ? ""
            : _libraryQuery.Length > 0 ? UiText.Get("library.no_results")
            : _filter == LibraryFilter.Mine ? UiText.Get("library.empty_mine")
            : _filter == LibraryFilter.Downloaded ? UiText.Get("library.empty_downloaded")
            : "";
    }

    void OfficialCard(int buildIndex, bool live)
    {
        // Sin origen: ya lo dicen los filtros, y el nombre necesita el sitio.
        var (picture, actions) = Card(_libraryContent, SceneSwitcher.DisplayName(buildIndex), null, live, () => PickScene(buildIndex));
        picture.texture = Resources.Load<Texture2D>("Thumbnails/" + SceneSwitcher.SceneName(buildIndex));
        if (picture.texture != null) picture.color = Color.white;
        UseButton(actions, live, () => PickScene(buildIndex));
    }

    void MineCard(MyScenes.Entry entry, bool live)
    {
        string id = entry.id;
        var (picture, actions) = Card(_libraryContent, entry.title, UiText.Get("library.source_mine"), live, () => PickUserScene(id));
        picture.texture = DiskThumbnail(_mineThumbnails, id, MyScenes.ThumbnailPath(id));
        if (picture.texture != null) picture.color = Color.white;
        UseButton(actions, live, () => PickUserScene(id));
        CardButton(actions, UiText.Get("menu.edit_scene"), () => OpenEditor(id));
        CardButton(actions, UiText.Get(entry.workshopId != null ? "workshop.publish_update" : "workshop.publish"), () => OpenPublish(id));
    }

    void CommunityCard(CommunityScenes.Entry entry, bool live)
    {
        string id = entry.id;
        string source = entry.author.Length > 0 ? entry.author : UiText.Get("library.source_downloaded");
        var (picture, actions) = Card(_libraryContent, entry.title, source, live, () => PickUserScene(id));
        picture.texture = DiskThumbnail(_communityThumbnails, id, CommunityScenes.ThumbnailPath(id));
        if (picture.texture != null) picture.color = Color.white;
        UseButton(actions, live, () => PickUserScene(id));
        if (entry.update > entry.version) CardButton(actions, UiText.Get("workshop.update"), () => UpdateCommunity(id), accent: true);
        bool armed = _removeArmed == id && Time.unscaledTime < _removeArmedUntil;
        CardButton(actions, UiText.Get(armed ? "editor.confirm" : "workshop.remove"), () =>
        {
            if (_removeArmed == id && Time.unscaledTime < _removeArmedUntil)
            {
                _removeArmed = null;
                RemoveCommunity(id);
            }
            else
            {
                _removeArmed = id;
                _removeArmedUntil = Time.unscaledTime + ConfirmSeconds;
                RebuildLibrary();
            }
        });
    }

    // "Usar". La que ya sale en la llamada no lo lleva: ya tiene el borde y la etiqueta en menta.
    void UseButton(RectTransform actions, bool live, UnityEngine.Events.UnityAction use)
    {
        if (!live) CardButton(actions, UiText.Get("library.use"), use);
    }

    void RemoveCommunity(string id)
    {
        try
        {
            if (SceneSwitcher.PlayingUserScene && SceneSwitcher.UserScene == id) SceneSwitcher.Select(0);
            CommunityScenes.Delete(id);
            Toast(UiText.Get("workshop.removed"));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            Debug.LogError($"ControlMenu: no se pudo quitar la escena descargada: {e.Message}");
            Toast(UiText.Get("matte.write_failed"));
        }
    }
}
