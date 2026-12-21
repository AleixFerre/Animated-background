using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// El Workshop desde la app: la sesión (iniciar sesión con Google, salir, borrar la cuenta), publicar una de "Mis
/// escenas", el índice firmado (<see cref="WorkshopIndex"/>, que sincroniza "Comunidad"), instalar escenas de la
/// galería y denunciarlas. La interfaz está en ControlMenu.Workshop.cs; las rutas, en <see cref="WorkshopApi"/>.
///
/// La app solo habla con internet aquí, y solo cuando se abre la pestaña "Comunidad" o el Workshop, o se pulsa algo
/// de ellos (ver SECURITY.md). Los tokens no se escriben nunca en el registro.
/// </summary>
// La sesión y el índice los vacía ResetStatics en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class Workshop
{
    /// <summary>Lo que se espera, como mucho, a que la persona termine en la página de Google.</summary>
    static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);
    // El índice se vuelve a pedir si tiene más de esto.
    const float IndexMaxAgeSeconds = 120f;
    const string IndexGeneratedKey = "MatteStudio.WorkshopIndexGenerated";

    static WorkshopSession _session;
    static bool _sessionLoaded;
    static WorkshopIndex _index;
    static float _indexAt = float.NegativeInfinity;

    /// <summary>Se ha iniciado o cerrado sesión.</summary>
    public static event Action SessionChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _session = null;
        _sessionLoaded = false;
        _index = null;
        _indexAt = float.NegativeInfinity;
        SessionChanged = null;
    }

    static WorkshopApi Api => MatteStudioApi.Client;

    static string SessionPath => Path.Combine(Application.persistentDataPath, "Workshop", "session.bin");

    // ---------- sesión ----------

    /// <summary>La sesión, si hay una que no ha caducado.</summary>
    public static WorkshopSession Session
    {
        get
        {
            if (!_sessionLoaded)
            {
                _sessionLoaded = true;
                _session = WorkshopSession.Load(SessionPath, DateTime.UtcNow);
            }
            if (_session != null && _session.Expired(DateTime.UtcNow)) ForgetSession();
            return _session;
        }
    }

    public static bool SignedIn => Session != null;

    /// <summary>Iniciar sesión: abre el navegador del sistema en la página de Google y espera la vuelta.</summary>
    public static async Task SignIn(CancellationToken cancel = default)
    {
        if (!WorkshopConfig.SignInConfigured) throw new NotConfiguredException();
        using var google = new GoogleSignIn(WorkshopConfig.GoogleClientId, WorkshopConfig.GoogleClientSecret, MatteStudioApi.Transport.Instance);
        Application.OpenURL(google.Begin());
        string idToken = await google.Finish(SignInTimeout, new GoogleSignIn.Pages
        {
            Title = "Matte Studio",
            Done = UiText.Get("workshop.browser_done"),
            Failed = UiText.Get("workshop.browser_failed"),
        }, cancel);
        var result = await Api.SignIn(idToken, cancel);
        _session = WorkshopSession.From(result, DateTime.UtcNow);
        _sessionLoaded = true;
        try
        {
            WorkshopSession.Save(SessionPath, _session);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning($"Workshop: la sesión no se pudo guardar en disco: {e.Message}");
        }
        SessionChanged?.Invoke();
    }

    /// <summary>Cerrar sesión: se olvida la sesión (en la API caduca sola).</summary>
    public static void SignOut() => ForgetSession();

    /// <summary>Borra la cuenta en el Workshop (DELETE /me) y cierra la sesión. Las escenas publicadas se quedan,
    /// sin autor; las pendientes se borran.</summary>
    public static async Task DeleteAccount(CancellationToken cancel = default)
    {
        await Authorized(token => Api.DeleteAccount(token, cancel));
        ForgetSession();
    }

    static void ForgetSession()
    {
        bool had = _session != null;
        _session = null;
        _sessionLoaded = true;
        WorkshopSession.Forget(SessionPath);
        if (had) SessionChanged?.Invoke();
    }

    /// <summary>No se ha iniciado sesión (o ha caducado).</summary>
    public sealed class SignInRequiredException : Exception
    {
    }

    /// <summary>Esta compilación no tiene el cliente de Google (<see cref="WorkshopConfig"/>) o la clave del
    /// Workshop (<see cref="WorkshopKeys"/>).</summary>
    public sealed class NotConfiguredException : Exception
    {
    }

    // Con la sesión; si la API dice que ya no vale (401), se olvida.
    static async Task<T> Authorized<T>(Func<string, Task<T>> call)
    {
        var session = Session ?? throw new SignInRequiredException();
        try
        {
            return await call(session.Token);
        }
        catch (WorkshopApi.Error e) when (e.Unauthorized)
        {
            ForgetSession();
            throw new SignInRequiredException();
        }
    }

    static Task Authorized(Func<string, Task> call) => Authorized<bool>(async token =>
    {
        await call(token);
        return true;
    });

    public static Task<WorkshopApi.Me> Me(CancellationToken cancel = default) => Authorized(token => Api.GetMe(token, cancel));

    /// <summary>Retira una escena propia: sale de la galería y de los ordenadores que la tenían.</summary>
    public static Task Withdraw(string sceneId, CancellationToken cancel = default) => Authorized(token => Api.Withdraw(token, sceneId, cancel));

    public static Task Report(string sceneId, string reason, CancellationToken cancel = default) =>
        Authorized(token => Api.Report(token, sceneId, MattePackage.CleanText(reason, 500), cancel));

    // ---------- publicar ----------

    /// <summary>
    /// Sube esa escena de "Mis escenas" (una versión nueva si ya se subió). Queda pendiente de revisión. Antes la
    /// valida aquí con las mismas reglas que la API. Lanza <see cref="MattePackage.LoadError"/> si no pasa,
    /// <see cref="WorkshopApi.Error"/> (422 con el motivo, 429 si ya subió las de hoy…) o
    /// <see cref="SignInRequiredException"/>.
    /// </summary>
    public static async Task<WorkshopApi.Upload> Publish(string myScene, string description, bool remixable, CancellationToken cancel = default)
    {
        var entry = MyScenes.Find(myScene) ?? throw new MattePackage.LoadError(MattePackage.Problem.Invalid, "la escena ya no está");
        var doc = MyScenes.Load(myScene) ?? throw new MattePackage.LoadError(MattePackage.Problem.Invalid, "la escena no se puede leer");
        string thumbnailPath = MyScenes.ThumbnailPath(myScene);
        if (!File.Exists(thumbnailPath)) throw new MissingThumbnailException();
        var package = MattePackage.Pack(doc, File.ReadAllBytes(thumbnailPath), entry.title, description, remixable);
        // La misma validación que hará la API (las piezas ya son del catálogo: el editor no deja poner otras).
        MattePackage.Unpack(package, _ => true, WorkshopKeys.None);

        string update = entry.workshopId;
        WorkshopApi.Upload upload;
        try
        {
            upload = await Authorized(token => Api.Publish(token, package, update, cancel));
        }
        catch (WorkshopApi.Error e) when (update != null && e.Status == 404)
        {
            // La de antes ya no está (rechazada o retirada): se sube como escena nueva.
            upload = await Authorized(token => Api.Publish(token, package, null, cancel));
        }
        MyScenes.SetWorkshop(myScene, upload.id, description, remixable);
        return upload;
    }

    /// <summary>La escena aún no tiene miniatura: se hace al guardarla en el editor.</summary>
    public sealed class MissingThumbnailException : Exception
    {
    }

    // ---------- índice y descargas ----------

    /// <summary>El último índice comprobado, o null.</summary>
    public static WorkshopIndex Index => _index;

    /// <summary>
    /// Pide el índice firmado, lo comprueba y sincroniza "Comunidad" (borra las retiradas, marca las que tienen
    /// versión nueva). Si el que había tiene menos de dos minutos, no lo vuelve a pedir (salvo con
    /// <paramref name="force"/>). Lanza <see cref="WorkshopIndex.Error"/> o <see cref="WorkshopApi.Error"/>.
    /// </summary>
    public static async Task<WorkshopIndex> RefreshIndex(bool force = false, CancellationToken cancel = default)
    {
        if (!WorkshopKeys.Configured) throw new NotConfiguredException();
        if (!force && _index != null && Time.realtimeSinceStartup - _indexAt < IndexMaxAgeSeconds) return _index;
        var index = WorkshopIndex.Verify(await Api.GetIndex(cancel), WorkshopKeys.Trusted);
        // Uno más viejo que el último que se aplicó (alguien repite uno antiguo) no se aplica: podría devolver
        // escenas ya retiradas.
        string last = PlayerPrefs.GetString(IndexGeneratedKey, "");
        if (DateTime.TryParse(last, null, System.Globalization.DateTimeStyles.RoundtripKind, out var lastDate) &&
            index.Generated < lastDate.ToUniversalTime())
            throw new WorkshopIndex.Error("índice más viejo que el último");
        PlayerPrefs.SetString(IndexGeneratedKey, index.Generated.ToString("o"));
        PlayerPrefs.Save();
        _index = index;
        _indexAt = Time.realtimeSinceStartup;
        int removed = CommunityScenes.Sync(index);
        if (removed > 0) Debug.Log($"Workshop: {removed} escenas retiradas del Workshop se han borrado de este ordenador.");
        return index;
    }

    /// <summary>Baja una escena de la galería, la comprueba (huella del índice, firma, escena) y la deja en
    /// "Comunidad". Lanza <see cref="CommunityScenes.InstallError"/>, <see cref="MattePackage.LoadError"/>,
    /// <see cref="WorkshopIndex.Error"/> o <see cref="WorkshopApi.Error"/>.</summary>
    public static async Task<CommunityScenes.Entry> Install(WorkshopApi.Scene scene, CancellationToken cancel = default)
    {
        var index = await RefreshIndex(false, cancel);
        // Recién publicada: el índice que había puede no tenerla todavía.
        if (!index.Scenes.ContainsKey(scene.id)) index = await RefreshIndex(true, cancel);
        if (!index.Scenes.TryGetValue(scene.id, out var entry)) throw new CommunityScenes.InstallError("no está en el índice");
        var matte = await Api.DownloadFile(scene.id, cancel);
        return CommunityScenes.Install(matte, entry, scene.author?.name);
    }

    /// <summary>Actualiza una de "Comunidad" a la versión del índice.</summary>
    public static async Task<CommunityScenes.Entry> Update(string sceneId, CancellationToken cancel = default) =>
        await Install(await Api.GetScene(sceneId, cancel), cancel);

    // ---------- mensajes ----------

    /// <summary>La clave de la tabla UI que explica ese fallo a la persona.</summary>
    public static string ErrorKey(Exception e) => e switch
    {
        SignInRequiredException => "workshop.sign_in_first",
        NotConfiguredException => "workshop.not_configured",
        MissingThumbnailException => "workshop.no_thumbnail",
        GoogleSignIn.Error { Denied: true } => "workshop.sign_in_cancelled",
        GoogleSignIn.Error => "workshop.sign_in_failed",
        WorkshopIndex.Error { Newer: true } => "matte.newer",
        WorkshopIndex.Error => "workshop.index_failed",
        CommunityScenes.InstallError => "workshop.download_failed",
        MattePackage.LoadError load => load.UiKey,
        WorkshopApi.Error { Network: true } => "workshop.offline",
        WorkshopApi.Error { Unavailable: true } => "workshop.asleep",
        WorkshopApi.Error api => api.Code switch
        {
            "invalid" => "matte.invalid",
            "too_big" => "matte.too_big",
            "newer" => "matte.newer",
            "not_remixable" => "workshop.not_remixable",
            "rate_limited" => "workshop.rate_limited",
            "not_found" => "workshop.not_found",
            _ => "workshop.error",
        },
        _ => "workshop.error",
    };
}
