using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// El Workshop en el menú (ver Workshop.cs y Assets/SceneEditor/README.md, "Workshop"):
//   - la pestaña "Comunidad": las escenas bajadas (CommunityScenes), con "Quitar" y "Actualizar", y la celda
//     "Explorar el Workshop", que abre su página;
//   - la página del Workshop, encima del menú: la cuenta (iniciar sesión con Google, cerrar sesión, borrar la
//     cuenta), la galería (buscar, páginas, miniaturas, instalar o actualizar, denunciar) y "Mis publicaciones"
//     (estado de cada una y "Retirar");
//   - "Publicar" en cada una de "Mis escenas": el diálogo con la descripción, si se puede remezclar, la licencia y
//     los motivos si la API no la acepta.
// Todo se construye en tiempo de ejecución con las mismas piezas que el resto del menú. Esc cierra primero el
// diálogo, luego la página.
public sealed partial class ControlMenu
{
    const float WorkshopWidth = 920f;
    const float ConfirmSeconds = 3f;

    // "Comunidad"
    GameObject _communityScroll;
    RectTransform _communityContent;
    readonly List<(Image frame, Text label, string id)> _communityCells = new();
    readonly Dictionary<string, (DateTime stamp, Texture2D texture)> _communityThumbnails = new();
    string _removeArmed;
    float _removeArmedUntil;

    // La página del Workshop
    GameObject _workshop;
    RectTransform _accountRow, _galleryContent, _mineList;
    GameObject _galleryView, _mineView, _searchBox, _pagingRow;
    InputField _searchField;
    Text _pageLabel, _workshopStatus;
    readonly List<(Image frame, Text label, bool mine)> _workshopTabs = new();
    bool _showPublications;
    string _query = "";
    int _page = 1;
    WorkshopApi.Page _lastPage;
    WorkshopApi.Me _lastMe;
    readonly Dictionary<string, Texture2D> _galleryThumbnails = new();
    int _galleryRequest; // para descartar respuestas de una búsqueda o página anterior
    string _withdrawArmed;
    float _withdrawArmedUntil;

    // El diálogo abierto (publicar, denunciar, borrar la cuenta), encima de todo.
    GameObject _dialog;
    CancellationTokenSource _workshopCancel = new();
    bool _working;

    CancellationToken WorkshopCancel => _workshopCancel.Token;

    void DestroyWorkshop()
    {
        _workshopCancel.Cancel();
        foreach (var (_, texture) in _communityThumbnails.Values) Destroy(texture);
        foreach (var texture in _galleryThumbnails.Values) Destroy(texture);
        _communityThumbnails.Clear();
        _galleryThumbnails.Clear();
    }

    void OnCommunityChanged()
    {
        if (_panel.activeSelf) RebuildCommunity();
        if (_workshop != null && _workshop.activeSelf && !_showPublications && _lastPage != null) RenderGallery(_lastPage);
    }

    void OnSessionChanged()
    {
        if (_workshop == null) return;
        RebuildAccount();
        if (_showPublications) LoadPublications();
        else if (_lastPage != null) RenderGallery(_lastPage); // "Denunciar" sale o no según quién ha iniciado sesión
    }

    void WorkshopLanguageChanged()
    {
        if (_workshop == null) return;
        RebuildAccount();
        if (_showPublications) RenderPublications();
        else if (_lastPage != null) RenderGallery(_lastPage);
        _workshopStatus.text = "";
        CloseDialog();
    }

    /// <summary>Esc: cierra el diálogo o la página del Workshop. False si no había nada que cerrar.</summary>
    bool CloseWorkshopLayer()
    {
        if (_dialog != null)
        {
            CloseDialog();
            return true;
        }
        if (_workshop != null && _workshop.activeSelf)
        {
            _workshop.SetActive(false);
            return true;
        }
        return false;
    }

    void CloseWorkshop()
    {
        CloseDialog();
        if (_workshop != null) _workshop.SetActive(false);
    }

    // ---------- "Comunidad" ----------

    void CommunityGrid(RectTransform panel)
    {
        (_communityScroll, _communityContent) =
            ScrollGrid(panel, "Comunidad", new Vector2(0f, -72f), new Vector2(ContentWidth, 2f * CellHeight + 12f));
    }

    void RebuildCommunity()
    {
        foreach (Transform child in _communityContent) Destroy(child.gameObject);
        _communityCells.Clear();

        // "Explorar el Workshop", la primera.
        var explore = Box("Explorar el Workshop", _communityContent, Surface);
        AddButton(explore.gameObject, OpenWorkshop);
        var big = new GameObject("Workshop", typeof(RectTransform)).GetComponent<RectTransform>();
        big.SetParent(explore, false);
        big.anchorMin = Vector2.zero;
        big.anchorMax = Vector2.one;
        big.offsetMin = new Vector2(3f, CaptionHeight);
        big.offsetMax = new Vector2(-3f, -3f);
        Label(big, "Workshop", 26, TextAnchor.MiddleCenter, Accent, strong: true);
        Caption(explore, UiText.Get("workshop.explore"));
        // "Recargar": el índice firmado otra vez (retiradas y versiones nuevas), sin salir y volver a entrar.
        if (WorkshopKeys.Configured) CornerButton(explore, UiText.Get("workshop.refresh"), right: true, RefreshCommunity);

        var used = new HashSet<string>();
        foreach (var entry in CommunityScenes.All)
        {
            used.Add(entry.id);
            _communityCells.Add(CommunityCell(entry));
        }
        foreach (var id in new List<string>(_communityThumbnails.Keys))
        {
            if (used.Contains(id)) continue;
            Destroy(_communityThumbnails[id].texture);
            _communityThumbnails.Remove(id);
        }
        RefreshScenes();
    }

    (Image frame, Text label, string id) CommunityCell(CommunityScenes.Entry entry)
    {
        string id = entry.id;
        var cell = Box(entry.title, _communityContent, Surface);
        AddButton(cell.gameObject, () => PickMine(id));
        var image = Picture(cell);
        image.texture = DiskThumbnail(_communityThumbnails, id, CommunityScenes.ThumbnailPath(id));
        if (image.texture == null) image.color = Background;
        var label = Caption(cell, entry.author.Length > 0 ? $"{entry.title} · {entry.author}" : entry.title);
        label.supportRichText = false; // títulos y nombres de otras personas

        // "Quitar" (pide un segundo clic), arriba a la derecha.
        bool armed = _removeArmed == id && Time.unscaledTime < _removeArmedUntil;
        CornerButton(cell, UiText.Get(armed ? "editor.confirm" : "workshop.remove"), right: true, () =>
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
                RebuildCommunity();
            }
        });
        // "Actualizar", arriba a la izquierda, si el índice dice que hay una versión nueva.
        if (entry.update > entry.version) CornerButton(cell, UiText.Get("workshop.update"), right: false, () => UpdateCommunity(id));
        return (cell.GetComponent<Image>(), label, id);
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
            Debug.LogError($"ControlMenu: no se pudo quitar la escena de Comunidad: {e.Message}");
            Toast(UiText.Get("matte.write_failed"));
        }
    }

    async void UpdateCommunity(string id)
    {
        if (_working) return;
        _working = true;
        try
        {
            var entry = await Workshop.Update(id, WorkshopCancel);
            if (this == null) return;
            Toast(UiText.Get("workshop.updated", Plain(entry.title)));
            if (SceneSwitcher.PlayingUserScene && SceneSwitcher.UserScene == id) SceneSwitcher.PlayUserScene(id);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Fail("actualizar", e);
        }
        finally
        {
            _working = false;
        }
    }

    async void RefreshCommunity()
    {
        if (_working) return;
        _working = true;
        try
        {
            await Workshop.RefreshIndex(true, WorkshopCancel);
            if (this != null) RebuildCommunity();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Fail("recargar Comunidad", e);
        }
        finally
        {
            _working = false;
        }
    }

    // Al abrir "Comunidad": el índice firmado borra las retiradas y marca las que tienen versión nueva. Si se pidió
    // hace poco no se vuelve a pedir, salvo con force (los botones "Recargar").
    async void SyncCommunity(bool force = false)
    {
        if (!WorkshopKeys.Configured) return;
        try
        {
            await Workshop.RefreshIndex(force, WorkshopCancel);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            // Sin red o el Workshop dormido: se queda como estaba, sin molestar.
            Debug.Log($"ControlMenu: el índice del Workshop no se pudo comprobar ({e.GetType().Name}: {e.Message})");
        }
    }

    // ---------- la página del Workshop ----------

    void OpenWorkshop()
    {
        if (_workshop == null) BuildWorkshop();
        _workshop.SetActive(true);
        _workshop.transform.SetAsLastSibling();
        RebuildAccount();
        ShowPublications(false);
        _workshopStatus.text = WorkshopKeys.Configured ? "" : UiText.Get("workshop.not_configured");
        SyncCommunity();
    }

    void BuildWorkshop()
    {
        var page = Box("Workshop", _panel.transform, Background);
        page.anchorMin = Vector2.zero;
        page.anchorMax = Vector2.one;
        page.offsetMin = page.offsetMax = Vector2.zero;
        _workshop = page.gameObject;

        // Arriba: "WORKSHOP" a la izquierda y la cuenta y "Volver" a la derecha.
        var header = new GameObject("Cabecera", typeof(RectTransform)).GetComponent<RectTransform>();
        header.SetParent(page, false);
        Place(header, new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(WorkshopWidth, 28f));
        Localized(Label(header, "", 15, TextAnchor.MiddleLeft, Accent, strong: true), () => "WORKSHOP");
        _accountRow = Row(header, "Cuenta", TextAnchor.MiddleRight);

        // Las pestañas a la izquierda; la búsqueda y "Recargar" a la derecha, aparte: entre las pestañas parecía una
        // más.
        var bar = new GameObject("Barra", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(page, false);
        Place(bar, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(ContentWidth, 24f));
        var tabs = Row(bar, "Pestañas", TextAnchor.MiddleLeft);
        foreach (bool mine in new[] { false, true })
        {
            var box = Box(mine ? "Mis publicaciones" : "Explorar", tabs, Surface);
            AddButton(box.gameObject, () => ShowPublications(mine));
            var label = Localized(Label(box, "", 12, TextAnchor.MiddleCenter, TextColor),
                () => UiText.Get(mine ? "workshop.my_publications" : "workshop.browse"));
            var element = box.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = label.preferredWidth + 24f;
            _fitted.Add((element, label));
            _workshopTabs.Add((box.GetComponent<Image>(), label, mine));
        }
        var actions = Row(bar, "Acciones", TextAnchor.MiddleRight, 12f);
        var search = new GameObject("Buscar", typeof(RectTransform)).GetComponent<RectTransform>();
        search.SetParent(actions, false);
        search.gameObject.AddComponent<LayoutElement>().preferredWidth = 300f;
        _searchBox = search.gameObject;
        var fieldBox = new GameObject("Campo", typeof(RectTransform)).GetComponent<RectTransform>();
        fieldBox.SetParent(search, false);
        fieldBox.anchorMin = Vector2.zero;
        fieldBox.anchorMax = Vector2.one;
        fieldBox.offsetMin = Vector2.zero;
        fieldBox.offsetMax = new Vector2(-84f, 0f);
        _searchField = Field(fieldBox, () => UiText.Get("workshop.search_hint"), 100, multiLine: false);
        _searchField.onSubmit.AddListener(_ => Search());
        var go = Box("Buscar", search, Surface);
        go.anchorMin = new Vector2(1f, 0f);
        go.anchorMax = Vector2.one;
        go.pivot = new Vector2(1f, 0.5f);
        go.offsetMin = new Vector2(-78f, 0f);
        go.offsetMax = Vector2.zero;
        AddButton(go.gameObject, Search);
        Localized(Label(go, "", 12, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("workshop.search"));
        var refresh = Box("Recargar", actions, Surface);
        AddButton(refresh.gameObject, RefreshWorkshop);
        var refreshLabel = Localized(Label(refresh, "", 12, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("workshop.refresh"));
        var refreshElement = refresh.gameObject.AddComponent<LayoutElement>();
        refreshElement.preferredWidth = refreshLabel.preferredWidth + 24f;
        _fitted.Add((refreshElement, refreshLabel));

        // La galería (rejilla) y "Mis publicaciones" (lista), en el mismo sitio.
        var area = new Vector2(ContentWidth, 2f * CellHeight + 12f);
        (_galleryView, _galleryContent) = ScrollGrid(page, "Galería", new Vector2(0f, -76f), area);
        var (mineView, mineContent) = ScrollGrid(page, "Mis publicaciones", new Vector2(0f, -76f), area);
        // Ya, no al final del frame: con la rejilla aún puesta, AddComponent de otro LayoutGroup daría null.
        DestroyImmediate(mineContent.GetComponent<GridLayoutGroup>());
        var list = mineContent.gameObject.AddComponent<VerticalLayoutGroup>();
        list.spacing = 6f;
        list.childControlWidth = list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        _mineView = mineView;
        _mineList = mineContent;

        // Páginas.
        var paging = new GameObject("Páginas", typeof(RectTransform)).GetComponent<RectTransform>();
        paging.SetParent(page, false);
        Place(paging, new Vector2(0.5f, 1f), new Vector2(0f, -396f), new Vector2(ContentWidth, 24f));
        _pagingRow = paging.gameObject;
        var pagingRow = Row(paging, "Botones", TextAnchor.MiddleCenter, 14f);
        RowButton(pagingRow, "‹", () => GoToPage(_page - 1));
        _pageLabel = Label(pagingRow, "", 12, TextAnchor.MiddleCenter, TextColor);
        _pageLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = 260f;
        RowButton(pagingRow, "›", () => GoToPage(_page + 1));

        // Avisos y errores.
        var status = new GameObject("Estado", typeof(RectTransform)).GetComponent<RectTransform>();
        status.SetParent(page, false);
        Place(status, new Vector2(0.5f, 1f), new Vector2(0f, -426f), new Vector2(ContentWidth, 40f));
        _workshopStatus = Label(status, "", 13, TextAnchor.UpperCenter, TextColor);
        _workshopStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
        _workshopStatus.supportRichText = false; // puede llevar texto de la API

        var footer = new GameObject("Pie", typeof(RectTransform)).GetComponent<RectTransform>();
        footer.SetParent(page, false);
        Place(footer, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(WorkshopWidth, 22f));
        Localized(Label(footer, "", 11, TextAnchor.MiddleCenter, TextColor), () => UiText.Get("workshop.footer"));
    }

    void RebuildAccount()
    {
        foreach (Transform child in _accountRow) Destroy(child.gameObject);
        var session = Workshop.Session;
        if (session != null)
        {
            var name = Label(_accountRow, UiText.Get("workshop.signed_in_as", session.AuthorName), 12, TextAnchor.MiddleRight, TextColor);
            name.supportRichText = false;
            name.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Min(260f, name.preferredWidth + 12f);
            RowButton(_accountRow, UiText.Get("workshop.sign_out"), () =>
            {
                Workshop.SignOut();
                _workshopStatus.text = UiText.Get("workshop.signed_out");
            });
            RowButton(_accountRow, UiText.Get("workshop.delete_account"), OpenDeleteAccount);
        }
        else if (WorkshopConfig.SignInConfigured)
        {
            RowButton(_accountRow, UiText.Get("workshop.sign_in"), () => SignIn(_workshopStatus), accent: true);
        }
        RowButton(_accountRow, UiText.Get("workshop.back"), () => _workshop.SetActive(false));
    }

    void ShowPublications(bool mine)
    {
        _showPublications = mine;
        foreach (var (frame, label, isMine) in _workshopTabs) Paint(frame, label, isMine == mine);
        _galleryView.SetActive(!mine);
        _searchBox.SetActive(!mine);
        _pagingRow.SetActive(!mine);
        _mineView.SetActive(mine);
        _workshopStatus.text = "";
        if (mine) LoadPublications();
        else LoadGallery(_page);
    }

    // "Recargar": la pestaña que se ve, otra vez desde la API, y el índice firmado (retiradas y versiones nuevas).
    void RefreshWorkshop()
    {
        if (_showPublications) LoadPublications();
        else LoadGallery(_page);
        SyncCommunity(force: true);
    }

    void Search()
    {
        _query = _searchField.text.Trim();
        LoadGallery(1);
    }

    void GoToPage(int page)
    {
        if (_lastPage == null || page < 1 || page > _lastPage.Pages) return;
        LoadGallery(page);
    }

    async void LoadGallery(int page)
    {
        int request = ++_galleryRequest;
        _workshopStatus.text = UiText.Get("workshop.loading");
        try
        {
            var result = await MatteStudioApi.Client.List(_query, page, WorkshopApi.DefaultPageSize, WorkshopCancel);
            if (this == null || request != _galleryRequest) return;
            _page = result.page;
            _lastPage = result;
            RenderGallery(result);
            _workshopStatus.text = result.total == 0
                ? UiText.Get(_query.Length > 0 ? "workshop.no_results" : "workshop.empty")
                : WorkshopKeys.Configured ? "" : UiText.Get("workshop.not_configured");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            if (this != null && request == _galleryRequest) Fail("cargar la galería", e);
        }
    }

    void RenderGallery(WorkshopApi.Page page)
    {
        foreach (Transform child in _galleryContent) Destroy(child.gameObject);
        var keep = new HashSet<string>();
        foreach (var scene in page.scenes) keep.Add(scene.id + "@" + scene.version);
        foreach (var key in new List<string>(_galleryThumbnails.Keys))
        {
            if (keep.Contains(key)) continue;
            Destroy(_galleryThumbnails[key]);
            _galleryThumbnails.Remove(key);
        }
        foreach (var scene in page.scenes) GalleryCell(scene);
        _pageLabel.text = UiText.Get("workshop.page", page.page, page.Pages, page.total);
    }

    void GalleryCell(WorkshopApi.Scene scene)
    {
        var cell = Box(scene.title, _galleryContent, Surface);
        var installed = CommunityScenes.Find(scene.id);
        bool current = installed != null && installed.version >= scene.version;
        AddButton(cell.gameObject, () =>
        {
            if (current) PickMine(scene.id);
            else Install(scene);
        });
        var image = Picture(cell);
        image.color = Background;
        GalleryThumbnail(scene, image);
        string author = scene.author != null ? scene.author.name : UiText.Get("workshop.no_author");
        var caption = Caption(cell, $"{scene.title} · {author}");
        caption.supportRichText = false; // títulos y nombres de otras personas
        if (current) Paint(cell.GetComponent<Image>(), caption, SceneSwitcher.PlayingUserScene && SceneSwitcher.UserScene == scene.id);

        string action = installed == null ? "workshop.install" : current ? "workshop.installed" : "workshop.update";
        CornerButton(cell, UiText.Get(action), right: true, () =>
        {
            if (current) PickMine(scene.id);
            else Install(scene);
        });
        // Las propias no se denuncian: se retiran desde "Mis publicaciones".
        if (!IsMine(scene)) CornerButton(cell, UiText.Get("workshop.report"), right: false, () => OpenReport(scene));
    }

    static bool IsMine(WorkshopApi.Scene scene) =>
        Workshop.Session != null && scene.author != null && !string.IsNullOrEmpty(scene.author.id) && scene.author.id == Workshop.Session.AuthorId;

    async void GalleryThumbnail(WorkshopApi.Scene scene, RawImage image)
    {
        string key = scene.id + "@" + scene.version;
        if (_galleryThumbnails.TryGetValue(key, out var cached))
        {
            image.texture = cached;
            image.color = Color.white;
            return;
        }
        try
        {
            var png = await MatteStudioApi.Client.DownloadThumbnail(scene.id, WorkshopCancel);
            if (this == null || image == null) return;
            if (_galleryThumbnails.TryGetValue(key, out cached))
            {
                image.texture = cached;
                image.color = Color.white;
                return;
            }
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Workshop: " + key };
            if (!texture.LoadImage(png, true))
            {
                Destroy(texture);
                return;
            }
            _galleryThumbnails[key] = texture;
            image.texture = texture;
            image.color = Color.white;
        }
        catch (OperationCanceledException)
        {
        }
        catch (WorkshopApi.Error)
        {
            // Sin miniatura: la celda se queda oscura.
        }
    }

    // Bajar, comprobar y enseñar una escena de la galería.
    async void Install(WorkshopApi.Scene scene)
    {
        if (_working) return;
        _working = true;
        _workshopStatus.text = UiText.Get("workshop.installing", scene.title); // sin rich text
        try
        {
            var entry = await Workshop.Install(scene, WorkshopCancel);
            if (this == null) return;
            _workshopStatus.text = "";
            Toast(UiText.Get("workshop.installed_as", Plain(entry.title)));
            SceneSwitcher.PlayUserScene(entry.id);
            SetOpen(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Fail("instalar", e);
        }
        finally
        {
            _working = false;
        }
    }

    // ---------- "Mis publicaciones" ----------

    async void LoadPublications()
    {
        foreach (Transform child in _mineList) Destroy(child.gameObject);
        _lastMe = null;
        if (!Workshop.SignedIn)
        {
            _workshopStatus.text = UiText.Get(WorkshopConfig.SignInConfigured ? "workshop.sign_in_first" : "workshop.sign_in_not_configured");
            return;
        }
        _workshopStatus.text = UiText.Get("workshop.loading");
        try
        {
            var me = await Workshop.Me(WorkshopCancel);
            if (this == null || !_showPublications) return;
            _lastMe = me;
            RenderPublications();
            _workshopStatus.text = me.scenes.Count == 0 ? UiText.Get("workshop.no_publications") : UiText.Get("workshop.publications_hint");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Fail("cargar tus publicaciones", e);
        }
    }

    void RenderPublications()
    {
        foreach (Transform child in _mineList) Destroy(child.gameObject);
        if (_lastMe == null) return;
        foreach (var scene in _lastMe.scenes)
        {
            var row = Box(scene.title, _mineList, Surface);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            var title = Label(row, scene.title, 13, TextAnchor.MiddleLeft, TextColor, strong: true);
            title.supportRichText = false;
            title.rectTransform.anchorMax = new Vector2(0.42f, 1f);
            title.rectTransform.offsetMin = new Vector2(12f, 0f);
            var state = Label(row, StateText(scene), 12, TextAnchor.MiddleLeft, TextColor);
            state.rectTransform.anchorMin = new Vector2(0.42f, 0f);
            state.rectTransform.offsetMax = new Vector2(-110f, 0f);
            state.horizontalOverflow = HorizontalWrapMode.Wrap;

            string id = scene.id;
            bool armed = _withdrawArmed == id && Time.unscaledTime < _withdrawArmedUntil;
            var withdraw = Box("Retirar", row, FloatingColor);
            Place(withdraw, new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(0f, 24f));
            Label(withdraw, UiText.Get(armed ? "editor.confirm" : "workshop.withdraw"), 12, TextAnchor.MiddleCenter, TextColor);
            FitToText(withdraw);
            AccentBar(withdraw);
            AddButton(withdraw.gameObject, () =>
            {
                if (_withdrawArmed == id && Time.unscaledTime < _withdrawArmedUntil)
                {
                    _withdrawArmed = null;
                    WithdrawScene(id);
                }
                else
                {
                    _withdrawArmed = id;
                    _withdrawArmedUntil = Time.unscaledTime + ConfirmSeconds;
                    RenderPublications();
                }
            });
        }
    }

    /// <summary>"Publicada (versión 2) · versión 3 pendiente de revisión", etc.</summary>
    static string StateText(WorkshopApi.MyScene scene)
    {
        if (scene.status == "published" && scene.pendingVersion != null)
            return UiText.Get("workshop.state_published_pending", scene.publishedVersion ?? 0, scene.pendingVersion);
        if (scene.status == "published") return UiText.Get("workshop.state_published", scene.publishedVersion ?? 0);
        return UiText.Get("workshop.state_pending", scene.pendingVersion ?? 1);
    }

    async void WithdrawScene(string id)
    {
        if (_working) return;
        _working = true;
        try
        {
            await Workshop.Withdraw(id, WorkshopCancel);
            if (this == null) return;
            // Si era de una de "Mis escenas", la próxima vez se publica como escena nueva.
            foreach (var entry in MyScenes.All)
                if (entry.workshopId == id) MyScenes.SetWorkshop(entry.id, null, entry.description, entry.remixable);
            Toast(UiText.Get("workshop.withdrawn"));
            LoadPublications();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Fail("retirar", e);
        }
        finally
        {
            _working = false;
        }
    }

    // ---------- iniciar sesión ----------

    // Abre el navegador y espera. El mensaje va en ese texto (el estado de la página o el de un diálogo).
    async void SignIn(Text message) => await SignInFlow(message);

    async Task<bool> SignInFlow(Text message)
    {
        if (_working) return false;
        if (!WorkshopConfig.SignInConfigured)
        {
            message.text = UiText.Get("workshop.sign_in_not_configured");
            return false;
        }
        _working = true;
        message.text = UiText.Get("workshop.signing_in");
        try
        {
            await Workshop.SignIn(WorkshopCancel);
            if (this == null) return false;
            if (message != null) message.text = UiText.Get("workshop.signed_in_as", Workshop.Session?.AuthorName ?? "");
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"ControlMenu: no se pudo iniciar sesión ({e.GetType().Name}: {e.Message})");
            if (this != null && message != null) message.text = UiText.Get(Workshop.ErrorKey(e));
            return false;
        }
        finally
        {
            _working = false;
        }
    }

    // ---------- publicar ----------

    void OpenPublish(string myScene)
    {
        var entry = MyScenes.Find(myScene);
        if (entry == null) return;
        var dialog = NewDialog();
        DialogText(dialog, UiText.Get(entry.workshopId != null ? "workshop.publish_update_title" : "workshop.publish_title", entry.title), 15, Accent, strong: true);
        var state = DialogText(dialog, "", 12, TextColor);
        if (entry.workshopId != null) ShowPublishState(entry.workshopId, state);

        var description = Field(DialogBox(dialog, 64f), () => UiText.Get("workshop.description_hint"), MattePackage.MaxDescriptionLength, multiLine: true);
        description.text = entry.description ?? "";

        bool remixable = entry.remixable;
        var remixRow = Row(DialogBox(dialog, 24f), "Remezclas", TextAnchor.MiddleLeft);
        var remixLabel = Label(remixRow, UiText.Get("workshop.remixable"), 12, TextAnchor.MiddleLeft, TextColor);
        remixLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = remixLabel.preferredWidth + 12f;
        var yes = RowButton(remixRow, UiText.Get("workshop.yes"), null);
        var no = RowButton(remixRow, UiText.Get("workshop.no"), null);
        void PaintRemix()
        {
            Paint(yes.frame, yes.label, remixable);
            Paint(no.frame, no.label, !remixable);
        }
        yes.frame.GetComponent<Button>().onClick.AddListener(() =>
        {
            remixable = true;
            PaintRemix();
        });
        no.frame.GetComponent<Button>().onClick.AddListener(() =>
        {
            remixable = false;
            PaintRemix();
        });
        PaintRemix();

        DialogText(dialog, UiText.Get("workshop.license"), 11, TextColor);
        var message = DialogText(dialog, "", 13, Accent);
        message.supportRichText = false;

        var buttons = Row(DialogBox(dialog, 28f), "Botones", TextAnchor.MiddleRight);
        if (!Workshop.SignedIn)
        {
            if (!WorkshopConfig.SignInConfigured) message.text = UiText.Get("workshop.sign_in_not_configured");
            RowButton(buttons, UiText.Get("workshop.sign_in"), async () =>
            {
                if (await SignInFlow(message) && this != null) OpenPublish(myScene);
            }, accent: true);
        }
        else
        {
            (Image frame, Text label) send = default;
            send = RowButton(buttons, UiText.Get(entry.workshopId != null ? "workshop.send_update" : "workshop.send"), async () =>
            {
                if (_working) return;
                _working = true;
                message.text = UiText.Get("workshop.uploading");
                try
                {
                    var upload = await Workshop.Publish(myScene, description.text, remixable, WorkshopCancel);
                    if (this == null || message == null) return;
                    message.text = UiText.Get("workshop.uploaded", upload.version);
                    send.frame.gameObject.SetActive(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"ControlMenu: no se pudo publicar ({e.GetType().Name}: {e.Message})");
                    if (this != null && message != null) message.text = Explain(e);
                }
                finally
                {
                    _working = false;
                }
            }, accent: true);
        }
        RowButton(buttons, UiText.Get("workshop.close"), CloseDialog);
    }

    async void ShowPublishState(string workshopId, Text state)
    {
        if (!Workshop.SignedIn) return;
        state.text = UiText.Get("workshop.loading");
        try
        {
            var me = await Workshop.Me(WorkshopCancel);
            if (this == null || state == null) return;
            var scene = me.scenes.Find(s => s.id == workshopId);
            state.text = scene != null ? StateText(scene) : UiText.Get("workshop.state_gone");
        }
        catch (Exception)
        {
            // Sin estado: se puede publicar igual.
            if (state != null) state.text = "";
        }
    }

    // ---------- denunciar y borrar la cuenta ----------

    void OpenReport(WorkshopApi.Scene scene)
    {
        var dialog = NewDialog();
        DialogText(dialog, UiText.Get("workshop.report_title", scene.title), 15, Accent, strong: true).supportRichText = false;
        var reason = Field(DialogBox(dialog, 64f), () => UiText.Get("workshop.report_hint"), 500, multiLine: true);
        var message = DialogText(dialog, "", 13, Accent);
        message.supportRichText = false;
        var buttons = Row(DialogBox(dialog, 28f), "Botones", TextAnchor.MiddleRight);
        if (!Workshop.SignedIn)
        {
            message.text = UiText.Get(WorkshopConfig.SignInConfigured ? "workshop.sign_in_to_report" : "workshop.sign_in_not_configured");
            RowButton(buttons, UiText.Get("workshop.sign_in"), async () =>
            {
                if (await SignInFlow(message) && this != null) OpenReport(scene);
            }, accent: true);
        }
        else
        {
            RowButton(buttons, UiText.Get("workshop.send_report"), async () =>
            {
                if (_working) return;
                if (MattePackage.CleanText(reason.text, 500).Length == 0)
                {
                    message.text = UiText.Get("workshop.report_empty");
                    return;
                }
                _working = true;
                try
                {
                    await Workshop.Report(scene.id, reason.text, WorkshopCancel);
                    if (this == null) return;
                    CloseDialog();
                    Toast(UiText.Get("workshop.reported"));
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception e)
                {
                    if (this != null && message != null) message.text = Explain(e);
                }
                finally
                {
                    _working = false;
                }
            }, accent: true);
        }
        RowButton(buttons, UiText.Get("workshop.cancel"), CloseDialog);
    }

    void OpenDeleteAccount()
    {
        var dialog = NewDialog();
        DialogText(dialog, UiText.Get("workshop.delete_account_title"), 15, Accent, strong: true);
        DialogText(dialog, UiText.Get("workshop.delete_account_text"), 12, TextColor);
        var message = DialogText(dialog, "", 13, Accent);
        var buttons = Row(DialogBox(dialog, 28f), "Botones", TextAnchor.MiddleRight);
        RowButton(buttons, UiText.Get("workshop.delete_account_confirm"), async () =>
        {
            if (_working) return;
            _working = true;
            try
            {
                await Workshop.DeleteAccount(WorkshopCancel);
                if (this == null) return;
                CloseDialog();
                Toast(UiText.Get("workshop.account_deleted"));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                if (this != null && message != null) message.text = Explain(e);
            }
            finally
            {
                _working = false;
            }
        }, accent: true);
        RowButton(buttons, UiText.Get("workshop.cancel"), CloseDialog);
    }

    // ---------- mensajes ----------

    // El texto para la persona; si la API dio un motivo (p. ej. por qué no acepta la escena), va debajo, tal cual.
    static string Explain(Exception e)
    {
        string text = UiText.Get(Workshop.ErrorKey(e));
        if (e is WorkshopApi.Error api && api.Status == 422 && api.Detail.Length > 0) text += "\n" + api.Detail;
        else if (e is MattePackage.LoadError load) text += "\n" + load.Message;
        return text;
    }

    void Fail(string what, Exception e)
    {
        Debug.LogWarning($"ControlMenu: Workshop, no se pudo {what} ({e.GetType().Name}: {e.Message})");
        if (this == null) return;
        if (_workshop != null && _workshop.activeSelf) _workshopStatus.text = Explain(e);
        else Toast(UiText.Get(Workshop.ErrorKey(e)));
    }

    // Un texto de otra persona dentro de un aviso (que admite rich text): sin etiquetas.
    static string Plain(string text) => (text ?? "").Replace('<', '‹').Replace('>', '›');

    // ---------- piezas de la interfaz ----------

    RectTransform NewDialog(float width = 540f)
    {
        CloseDialog();
        var blocker = Box("Diálogo", _panel.transform, new Color(0f, 0f, 0f, 0.6f));
        blocker.anchorMin = Vector2.zero;
        blocker.anchorMax = Vector2.one;
        blocker.offsetMin = blocker.offsetMax = Vector2.zero;
        blocker.SetAsLastSibling();
        _dialog = blocker.gameObject;

        var box = Box("Recuadro", blocker, Background);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(width, 0f);
        var layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(20, 20, 16, 16);
        layout.spacing = 10f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        AccentBar(box);
        box.Find("Acento").gameObject.AddComponent<LayoutElement>().ignoreLayout = true; // la raya no ocupa sitio
        return box;
    }

    void CloseDialog()
    {
        if (_dialog != null) Destroy(_dialog);
        _dialog = null;
    }

    Text DialogText(RectTransform dialog, string text, int size, Color color, bool strong = false)
    {
        var label = Label(dialog, text, size, TextAnchor.UpperLeft, color, strong);
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        return label;
    }

    // Un recuadro vacío de ese alto en el diálogo, para poner algo dentro.
    static RectTransform DialogBox(RectTransform dialog, float height)
    {
        var box = new GameObject("Hueco", typeof(RectTransform)).GetComponent<RectTransform>();
        box.SetParent(dialog, false);
        box.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        return box;
    }

    // Una fila que reparte sus hijos de izquierda a derecha (o desde la derecha), ocupando su padre.
    static RectTransform Row(RectTransform parent, string name, TextAnchor alignment, float spacing = 6f)
    {
        var row = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        row.SetParent(parent, false);
        row.anchorMin = Vector2.zero;
        row.anchorMax = Vector2.one;
        row.offsetMin = row.offsetMax = Vector2.zero;
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childAlignment = alignment;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        return row;
    }

    (Image frame, Text label) RowButton(RectTransform row, string text, UnityEngine.Events.UnityAction onClick, bool accent = false)
    {
        var box = Box(text, row, Surface);
        AddButton(box.gameObject, onClick ?? (() => { }));
        var label = Label(box, text, 12, TextAnchor.MiddleCenter, TextColor);
        box.gameObject.AddComponent<LayoutElement>().preferredWidth = label.preferredWidth + 24f;
        var frame = box.GetComponent<Image>();
        if (accent) Paint(frame, label, true);
        return (frame, label);
    }

    // Un botón pequeño en una esquina de arriba de una celda, como "Editar" en "Mis escenas".
    void CornerButton(RectTransform cell, string text, bool right, UnityEngine.Events.UnityAction onClick)
    {
        var box = Box(text, cell, FloatingColor);
        Place(box, new Vector2(right ? 1f : 0f, 1f), new Vector2(right ? -8f : 8f, -8f), new Vector2(0f, 22f));
        Label(box, text, 12, TextAnchor.MiddleCenter, TextColor);
        FitToText(box);
        AccentBar(box);
        AddButton(box.gameObject, onClick);
    }

    InputField Field(RectTransform box, Func<string> hint, int limit, bool multiLine)
    {
        var frame = box.gameObject.AddComponent<Image>();
        frame.color = Surface;
        var text = Label(box, "", 13, multiLine ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, TextColor);
        text.supportRichText = false;
        text.horizontalOverflow = multiLine ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.rectTransform.offsetMin = new Vector2(8f, 4f);
        text.rectTransform.offsetMax = new Vector2(-8f, -4f);
        var placeholder = Localized(Label(box, "", 13, multiLine ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft,
            new Color(TextColor.r, TextColor.g, TextColor.b, 0.4f)), hint);
        placeholder.rectTransform.offsetMin = new Vector2(8f, 4f);
        placeholder.rectTransform.offsetMax = new Vector2(-8f, -4f);

        var field = box.gameObject.AddComponent<InputField>();
        field.targetGraphic = frame;
        field.textComponent = text;
        field.placeholder = placeholder;
        field.characterLimit = limit;
        field.lineType = multiLine ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
        field.customCaretColor = true;
        field.caretColor = Accent;
        field.selectionColor = new Color(Accent.r, Accent.g, Accent.b, 0.35f);
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        return field;
    }

    // Una miniatura del disco, guardada mientras el archivo no cambie.
    static Texture2D DiskThumbnail(Dictionary<string, (DateTime stamp, Texture2D texture)> cache, string id, string path)
    {
        if (!System.IO.File.Exists(path)) return null;
        var stamp = System.IO.File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(id, out var cached))
        {
            if (cached.stamp == stamp) return cached.texture;
            Destroy(cached.texture);
            cache.Remove(id);
        }
        try
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Comunidad: " + id };
            if (!texture.LoadImage(System.IO.File.ReadAllBytes(path), true))
            {
                Destroy(texture);
                return null;
            }
            cache[id] = (stamp, texture);
            return texture;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
