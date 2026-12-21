using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// El Workshop en el estudio (ver Workshop.cs, ControlMenu.cs y Assets/SceneEditor/README.md, "Workshop"):
//   - la sección Workshop: la cuenta arriba a la derecha (iniciar sesión con Google, cerrar sesión, borrar la cuenta),
//     las pestañas "Explorar" (la galería: miniaturas, bajar o actualizar, denunciar, páginas) y "Mis publicaciones"
//     (estado de cada una y "Retirar"), y la búsqueda y "Recargar" a la derecha, fuera de las pestañas;
//   - lo bajado sale en la Biblioteca (ControlMenu.Library.cs), con "Actualizar" y "Quitar";
//   - "Publicar" en cada una de "Mis escenas": el diálogo con la descripción, si se puede remezclar, la licencia y
//     los motivos si la API no la acepta.
// Todo se construye en tiempo de ejecución con las mismas piezas que el resto del estudio. Esc cierra primero el
// diálogo y luego el estudio.
public sealed partial class ControlMenu
{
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

    bool WorkshopVisible => _panel.activeSelf && _section == Section.Workshop;

    void DestroyWorkshop()
    {
        _workshopCancel.Cancel();
        foreach (var texture in _galleryThumbnails.Values) Destroy(texture);
        _galleryThumbnails.Clear();
    }

    void OnCommunityChanged()
    {
        if (_panel.activeSelf && _section == Section.Library) RebuildLibrary();
        if (WorkshopVisible && !_showPublications && _lastPage != null) RenderGallery(_lastPage);
    }

    void OnSessionChanged()
    {
        RebuildAccount();
        if (!WorkshopVisible) return;
        if (_showPublications) LoadPublications();
        else if (_lastPage != null) RenderGallery(_lastPage); // "Denunciar" sale o no según quién ha iniciado sesión
    }

    void WorkshopLanguageChanged()
    {
        RebuildAccount();
        if (_showPublications) RenderPublications();
        else if (_lastPage != null) RenderGallery(_lastPage);
        _workshopStatus.text = "";
        CloseDialog();
    }

    /// <summary>Esc: cierra el diálogo abierto. False si no había ninguno.</summary>
    bool CloseDialogLayer()
    {
        if (_dialog == null) return false;
        CloseDialog();
        return true;
    }

    // ---------- lo bajado ----------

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

    // Al abrir la Biblioteca o el Workshop: el índice firmado borra las retiradas y marca las que tienen versión
    // nueva. Si se pidió hace poco no se vuelve a pedir, salvo con force ("Recargar").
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

    // ---------- la sección Workshop ----------

    void OpenWorkshop()
    {
        RebuildAccount();
        ShowPublications(_showPublications);
        if (!WorkshopKeys.Configured) _workshopStatus.text = UiText.Get("workshop.not_configured");
        SyncCommunity();
    }

    void BuildWorkshop(RectTransform root)
    {
        _accountRow = SectionHeader(root, () => UiText.Get("nav.workshop"));

        // Las pestañas a la izquierda; la búsqueda y "Recargar" a la derecha, aparte: entre las pestañas parecía una
        // más.
        float barTop = HeaderHeight + 10f;
        var bar = Strip(root, "Barra", barTop, 28f);
        var tabs = Row(bar, "Pestañas", TextAnchor.MiddleLeft);
        foreach (bool mine in new[] { false, true })
        {
            var (frame, label) = LocalizedButton(tabs, () => UiText.Get(mine ? "workshop.my_publications" : "workshop.browse"),
                () => ShowPublications(mine));
            _workshopTabs.Add((frame, label, mine));
        }
        var actions = Row(bar, "Acciones", TextAnchor.MiddleRight, 8f);
        var search = new GameObject("Buscar", typeof(RectTransform)).GetComponent<RectTransform>();
        search.SetParent(actions, false);
        search.gameObject.AddComponent<LayoutElement>().preferredWidth = 230f;
        _searchBox = search.gameObject;
        _searchField = SearchField(search, () => UiText.Get("workshop.search_hint"), 100);
        // Busca al pulsar Enter y al salir del campo (sin botón "Buscar"). Salir sin cambiar nada no vuelve a pedir lo
        // mismo; Enter sí (sirve para repetir la búsqueda).
        _searchField.onEndEdit.AddListener(_ =>
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            bool enter = keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
            if (enter || _searchField.text.Trim() != _query) Search();
        });
        LocalizedButton(actions, () => UiText.Get("workshop.refresh"), RefreshWorkshop);

        // La galería (rejilla) y "Mis publicaciones" (lista), en el mismo sitio.
        var area = Fill(root, "Contenido", barTop + 28f + 14f, 60f);
        (_galleryView, _galleryContent) = ScrollGrid(area, "Galería");
        (_mineView, _mineList) = ScrollList(area, "Mis publicaciones");

        // Abajo: las páginas y los avisos.
        var paging = BottomStrip(root, "Páginas", 30f, 24f);
        _pagingRow = paging.gameObject;
        var pagingRow = Row(paging, "Botones", TextAnchor.MiddleCenter, 14f);
        RowButton(pagingRow, "‹", () => GoToPage(_page - 1));
        _pageLabel = Label(pagingRow, "", 12, TextAnchor.MiddleCenter, TextColor);
        _pageLabel.gameObject.AddComponent<LayoutElement>().preferredWidth = 260f;
        RowButton(pagingRow, "›", () => GoToPage(_page + 1));

        _workshopStatus = Label(BottomStrip(root, "Estado", 0f, 28f), "", 12, TextAnchor.MiddleCenter, TextColor);
        _workshopStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
        _workshopStatus.supportRichText = false; // puede llevar texto de la API
    }

    // Una franja de todo el ancho del padre, a esa distancia de abajo y con ese alto.
    static RectTransform BottomStrip(RectTransform parent, string name, float bottom, float height)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.offsetMin = new Vector2(0f, bottom);
        rect.offsetMax = new Vector2(0f, bottom + height);
        return rect;
    }

    // La cuenta, arriba a la derecha.
    void RebuildAccount()
    {
        foreach (Transform child in _accountRow) Destroy(child.gameObject);
        var session = Workshop.Session;
        if (session != null)
        {
            var name = Label(_accountRow, UiText.Get("workshop.signed_in_as", session.AuthorName), 12, TextAnchor.MiddleRight, Muted);
            name.supportRichText = false;
            name.gameObject.AddComponent<LayoutElement>().preferredWidth = Mathf.Min(240f, name.preferredWidth + 12f);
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

    // Una tarjeta de la galería: "Bajar" (o "Actualizar" si hay versión nueva, o "Usar" si ya está) y "Denunciar".
    void GalleryCell(WorkshopApi.Scene scene)
    {
        var installed = CommunityScenes.Find(scene.id);
        bool current = installed != null && installed.version >= scene.version;
        bool live = current && SceneSwitcher.PlayingUserScene && SceneSwitcher.UserScene == scene.id;
        void Act()
        {
            if (current) PickUserScene(scene.id);
            else Install(scene);
        }
        string author = scene.author != null ? scene.author.name : UiText.Get("workshop.no_author");
        var (picture, actions) = Card(_galleryContent, scene.title, author, live, Act);
        GalleryThumbnail(scene, picture);

        if (current) UseButton(actions, live, Act);
        else CardButton(actions, UiText.Get(installed == null ? "workshop.install" : "workshop.update"), Act, accent: true);
        // Las propias no se denuncian: se retiran desde "Mis publicaciones".
        if (!IsMine(scene)) CardButton(actions, UiText.Get("workshop.report"), () => OpenReport(scene));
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
            ShowSection(Section.Library); // ahí se ve que ya sale en la llamada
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
            _workshopStatus.text = me.scenes.Count == 0 ? UiText.Get("workshop.no_publications") : "";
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
        if (WorkshopVisible) _workshopStatus.text = Explain(e);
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
}
