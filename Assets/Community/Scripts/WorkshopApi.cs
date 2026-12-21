using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

/// <summary>Una petición HTTP, tal cual se manda.</summary>
public sealed class WorkshopRequest
{
    public string Method = "GET";
    public string Url;
    public byte[] Body;
    public string ContentType;
    /// <summary>La sesión de la API (Authorization: Bearer …). Nunca se escribe en el registro.</summary>
    public string Bearer;
}

/// <summary>Lo que contestó el servidor. <see cref="Status"/> es 0 si no hubo respuesta (sin red).</summary>
public readonly struct WorkshopResponse
{
    public readonly long Status;
    public readonly byte[] Body;
    /// <summary>La cabecera Retry-After, o null.</summary>
    public readonly string RetryAfter;
    /// <summary>El fallo de red, si no hubo respuesta.</summary>
    public readonly string NetworkError;

    public WorkshopResponse(long status, byte[] body, string retryAfter, string networkError)
    {
        Status = status;
        Body = body ?? Array.Empty<byte>();
        RetryAfter = retryAfter;
        NetworkError = networkError;
    }

    public bool Ok => Status >= 200 && Status < 300;
    public string Text => Encoding.UTF8.GetString(Body);
}

/// <summary>Quien manda las peticiones: UnityWebRequest en la app (<see cref="MatteStudioApi"/>), HttpClient en las
/// pruebas fuera de Unity. No lanza por fallos de red ni de HTTP: los devuelve en la respuesta.</summary>
public interface IWorkshopTransport
{
    Task<WorkshopResponse> Send(WorkshopRequest request, CancellationToken cancel);
}

/// <summary>
/// Las rutas de la API del Workshop (repositorio privado MatteStudio-API, src/app.ts) y la forma de sus
/// respuestas (src/store.ts), sin nada de Unity. Los errores llegan como <c>{ "error": código, "detail": texto }</c>
/// y aquí salen como <see cref="Error"/>.
///
/// Railway duerme el servicio entero (la API y su base de datos) cuando nadie lo usa. La primera petición lo
/// despierta y, mientras arranca, el servidor contesta 503 (o el proxy de Railway 502 / 504). Eso no es un error
/// para el usuario: se vuelve a intentar en silencio, esperando cada vez más (0,5 s, 1 s, 2 s, 4 s y luego 5 s,
/// o lo que diga Retry-After) durante como mucho <see cref="WakeSeconds"/>.
///   - Lecturas y borrados (GET, DELETE): se repiten con 502, 503 y 504.
///   - Envíos (POST): antes se despierta el servicio con GET /health si hace rato que no contesta, y luego se
///     repiten solo con 502 y 503 (la petición no llegó a hacerse). Un 504 puede ser una subida que sí se guardó:
///     no se repite, se avisa.
/// </summary>
public sealed class WorkshopApi
{
    public const int DefaultPageSize = 12;

    /// <summary>Un error de la API (o de red, con <see cref="Status"/> 0). <see cref="Code"/> es el "error" de la
    /// respuesta (invalid, too_big, newer, not_remixable, rate_limited, unauthorized, not_found…).</summary>
    public sealed class Error : Exception
    {
        public readonly long Status;
        public readonly string Code;
        public readonly string Detail;

        public Error(long status, string code, string detail) : base($"{status} {code}: {detail}")
        {
            Status = status;
            Code = code ?? "";
            Detail = detail ?? "";
        }

        public bool Network => Status == 0;
        public bool Unauthorized => Status == 401;
        /// <summary>El servicio no despertó a tiempo (o no está configurado).</summary>
        public bool Unavailable => Status is 502 or 503 or 504;
    }

    // ---------- lo que devuelve ----------

    public sealed class Author
    {
        public string id;
        public string name;
    }

    /// <summary>POST /auth/google.</summary>
    public sealed class SignInResult
    {
        public string token;
        public int expiresIn;
        public Author author;
    }

    /// <summary>Una escena publicada (GET /scenes, GET /scenes/{id}).</summary>
    public sealed class Scene
    {
        public string id;
        public string title;
        public string description;
        public int version;
        /// <summary>Null si el autor borró su cuenta.</summary>
        public Author author;
        public bool remixable;
        public string remixOf;
        public int catalog;
        public string minApp;
        public long size;
        public string sha256;
        public string publishedAt;
    }

    public sealed class Page
    {
        public int page;
        public int limit;
        public int total;
        public List<Scene> scenes = new();

        public int Pages => limit <= 0 ? 1 : Math.Max(1, (total + limit - 1) / limit);
    }

    /// <summary>Una escena del autor (GET /me): publicada, pendiente de revisión o las dos cosas.</summary>
    public sealed class MyScene
    {
        public string id;
        public string title;
        /// <summary>"pending" (nunca publicada) o "published".</summary>
        public string status;
        public int? publishedVersion;
        public string publishedAt;
        public int? pendingVersion;
        public string pendingSince;
    }

    public sealed class Me
    {
        public string id;
        public string name;
        public List<MyScene> scenes = new();
    }

    /// <summary>POST /scenes: la versión subida, siempre pendiente de revisión.</summary>
    public sealed class Upload
    {
        public string id;
        public int version;
        public string status;
    }

    // ---------- el cliente ----------

    public readonly string BaseUrl;
    public float WakeSeconds = 45f;

    readonly IWorkshopTransport _transport;
    readonly Func<float, CancellationToken, Task> _delay;
    readonly Func<double> _clock;
    double _awakeAt = double.NegativeInfinity;

    const float FirstWait = 0.5f, MaxWait = 5f;
    // Si contestó hace menos de esto, se da por despierto y un POST no pasa antes por /health.
    const double AwakeSeconds = 60;

    /// <param name="delay">Esperar esos segundos (por defecto Task.Delay).</param>
    /// <param name="clock">Segundos de un reloj que no se para (por defecto un Stopwatch).</param>
    public WorkshopApi(string baseUrl, IWorkshopTransport transport, Func<float, CancellationToken, Task> delay = null,
        Func<double> clock = null)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _transport = transport;
        _delay = delay ?? ((seconds, cancel) => Task.Delay(TimeSpan.FromSeconds(seconds), cancel));
        if (clock == null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.Elapsed.TotalSeconds;
        }
        _clock = clock;
    }

    /// <summary>GET /health: true si la API y su base de datos responden (despertándolas si dormían).</summary>
    public async Task<bool> Health(CancellationToken cancel = default)
    {
        var response = await Send(new WorkshopRequest { Url = BaseUrl + "/health" }, Retry.Wake, cancel);
        return response.Ok;
    }

    /// <summary>POST /auth/google: cambia el token de identidad de Google por una sesión de la API (1 hora).</summary>
    public async Task<SignInResult> SignIn(string googleIdToken, CancellationToken cancel = default)
    {
        var body = Encoding.UTF8.GetBytes("{\"idToken\":" + JsonString(googleIdToken) + "}");
        var root = Object(await Call("POST", "/auth/google", body, "application/json", null, cancel));
        return new SignInResult
        {
            token = Str(root, "token") ?? throw Malformed("token"),
            expiresIn = Int(root, "expiresIn") ?? 3600,
            author = ReadAuthor(Get(root, "author")) ?? throw Malformed("author"),
        };
    }

    /// <summary>GET /me: la cuenta y sus escenas.</summary>
    public async Task<Me> GetMe(string token, CancellationToken cancel = default)
    {
        var root = Object(await Call("GET", "/me", null, null, token, cancel));
        var me = new Me { id = Str(root, "id"), name = Str(root, "name") };
        foreach (var item in Array(root, "scenes"))
        {
            if (item is not Dictionary<string, object> scene) continue;
            me.scenes.Add(new MyScene
            {
                id = Str(scene, "id"),
                title = Str(scene, "title") ?? "",
                status = Str(scene, "status") ?? "",
                publishedVersion = Int(scene, "publishedVersion"),
                publishedAt = Str(scene, "publishedAt"),
                pendingVersion = Int(scene, "pendingVersion"),
                pendingSince = Str(scene, "pendingSince"),
            });
        }
        return me;
    }

    /// <summary>DELETE /me: borra la cuenta. Sus escenas publicadas se quedan, sin autor; las pendientes se borran.</summary>
    public async Task DeleteAccount(string token, CancellationToken cancel = default) =>
        await Call("DELETE", "/me", null, null, token, cancel);

    /// <summary>POST /scenes (o /scenes?scene={id} para subir una versión nueva de una suya): el .matte sin firmar.
    /// Queda pendiente de revisión. Si no pasa la validación, <see cref="Error"/> con 422 y el motivo.</summary>
    public async Task<Upload> Publish(string token, byte[] matte, string updateSceneId = null, CancellationToken cancel = default)
    {
        string path = "/scenes" + (updateSceneId != null ? "?scene=" + Uri.EscapeDataString(updateSceneId) : "");
        var root = Object(await Call("POST", path, matte, "application/octet-stream", token, cancel));
        return new Upload
        {
            id = Str(root, "id") ?? throw Malformed("id"),
            version = Int(root, "version") ?? throw Malformed("version"),
            status = Str(root, "status") ?? "pending",
        };
    }

    /// <summary>DELETE /scenes/{id}: el autor retira su escena (de la galería y de los ordenadores que la tienen).</summary>
    public async Task Withdraw(string token, string sceneId, CancellationToken cancel = default) =>
        await Call("DELETE", "/scenes/" + Uri.EscapeDataString(sceneId), null, null, token, cancel);

    /// <summary>GET /scenes: la galería, la más nueva primero, con búsqueda en título y descripción.</summary>
    public async Task<Page> List(string query, int page, int limit = DefaultPageSize, CancellationToken cancel = default)
    {
        var path = new StringBuilder("/scenes?page=").Append(Math.Max(1, page).ToString(CultureInfo.InvariantCulture))
            .Append("&limit=").Append(Math.Max(1, limit).ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(query)) path.Append("&q=").Append(Uri.EscapeDataString(query.Trim()));
        var root = Object(await Call("GET", path.ToString(), null, null, null, cancel));
        var result = new Page
        {
            page = Int(root, "page") ?? page,
            limit = Int(root, "limit") ?? limit,
            total = Int(root, "total") ?? 0,
        };
        foreach (var item in Array(root, "scenes"))
            if (item is Dictionary<string, object> scene)
                result.scenes.Add(ReadScene(scene));
        return result;
    }

    /// <summary>GET /scenes/{id}: una escena publicada.</summary>
    public async Task<Scene> GetScene(string sceneId, CancellationToken cancel = default) =>
        ReadScene(Object(await Call("GET", "/scenes/" + Uri.EscapeDataString(sceneId), null, null, null, cancel)));

    /// <summary>GET /scenes/{id}/file: el .matte firmado, sin comprobar (eso lo hace quien lo pide).</summary>
    public Task<byte[]> DownloadFile(string sceneId, CancellationToken cancel = default) =>
        Call("GET", "/scenes/" + Uri.EscapeDataString(sceneId) + "/file", null, null, null, cancel);

    /// <summary>GET /preview/{ticket}: la versión pendiente de revisión a la que apunta un enlace de "Abrir en Matte
    /// Studio" del panel de administración (dura 5 minutos), sin comprobar.</summary>
    public Task<byte[]> DownloadPreview(string ticket, CancellationToken cancel = default) =>
        Call("GET", "/preview/" + Uri.EscapeDataString(ticket), null, null, null, cancel);

    /// <summary>GET /scenes/{id}/thumbnail: la miniatura (PNG recodificado por la API).</summary>
    public Task<byte[]> DownloadThumbnail(string sceneId, CancellationToken cancel = default) =>
        Call("GET", "/scenes/" + Uri.EscapeDataString(sceneId) + "/thumbnail", null, null, null, cancel);

    /// <summary>POST /scenes/{id}/report: denunciar una escena publicada (con sesión; hay un límite al día).</summary>
    public async Task Report(string token, string sceneId, string reason, CancellationToken cancel = default)
    {
        var body = Encoding.UTF8.GetBytes("{\"reason\":" + JsonString(reason) + "}");
        await Call("POST", "/scenes/" + Uri.EscapeDataString(sceneId) + "/report", body, "application/json", token, cancel);
    }

    /// <summary>GET /index: el texto del índice firmado, sin comprobar (<see cref="WorkshopIndex.Verify"/>).</summary>
    public async Task<string> GetIndex(CancellationToken cancel = default) =>
        Encoding.UTF8.GetString(await Call("GET", "/index", null, null, null, cancel));

    // ---------- peticiones ----------

    enum Retry
    {
        /// <summary>GET y DELETE: se repite con 502, 503 y 504.</summary>
        Wake,
        /// <summary>POST: solo con 502 y 503.</summary>
        Send,
    }

    async Task<byte[]> Call(string method, string path, byte[] body, string contentType, string token, CancellationToken cancel)
    {
        var retry = method == "POST" ? Retry.Send : Retry.Wake;
        if (retry == Retry.Send && _clock() - _awakeAt > AwakeSeconds) await Health(cancel);
        var response = await Send(new WorkshopRequest
        {
            Method = method,
            Url = BaseUrl + path,
            Body = body,
            ContentType = contentType,
            Bearer = token,
        }, retry, cancel);
        if (response.Ok) return response.Body;
        throw ErrorFrom(response);
    }

    async Task<WorkshopResponse> Send(WorkshopRequest request, Retry retry, CancellationToken cancel)
    {
        double deadline = _clock() + WakeSeconds;
        float wait = FirstWait;
        while (true)
        {
            var response = await _transport.Send(request, cancel);
            cancel.ThrowIfCancellationRequested();
            bool waking = retry == Retry.Wake ? response.Status is 502 or 503 or 504 : response.Status is 502 or 503;
            if (!waking)
            {
                if (response.Status != 0) _awakeAt = _clock();
                return response;
            }
            float delay = Math.Min(RetryAfter(response.RetryAfter) ?? wait, MaxWait);
            if (_clock() + delay > deadline) return response; // no ha despertado: se rinde
            await _delay(delay, cancel);
            wait = Math.Min(wait * 2f, MaxWait);
        }
    }

    // Retry-After en segundos ("3"); la forma con fecha no la usa la API.
    static float? RetryAfter(string header) =>
        float.TryParse(header, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) && seconds >= 0f ? seconds : null;

    /// <summary>El error de una respuesta que no es 2xx: { error, detail } si lo trae.</summary>
    public static Error ErrorFrom(WorkshopResponse response)
    {
        if (response.Status == 0) return new Error(0, "network", response.NetworkError ?? "sin respuesta");
        string code = null, detail = null;
        try
        {
            if (StrictJson.Parse(response.Text) is Dictionary<string, object> root)
            {
                code = Str(root, "error");
                detail = Str(root, "detail");
            }
        }
        catch (StrictJson.Error)
        {
            // Una página de error del proxy, no de la API.
        }
        catch (ArgumentException)
        {
            // Bytes que no son texto.
        }
        return new Error(response.Status, code ?? "http_" + response.Status, detail ?? "");
    }

    // ---------- JSON ----------

    /// <summary>Un texto como literal JSON, con comillas.</summary>
    public static string JsonString(string text)
    {
        var json = new StringBuilder((text?.Length ?? 0) + 2).Append('"');
        foreach (char c in text ?? "")
        {
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                default:
                    if (c < 0x20 || c is '\u2028' or '\u2029') json.Append("\\u").Append(((int)c).ToString("x4"));
                    else json.Append(c);
                    break;
            }
        }
        return json.Append('"').ToString();
    }

    static Dictionary<string, object> Object(byte[] body)
    {
        try
        {
            if (StrictJson.Parse(new UTF8Encoding(false, true).GetString(body)) is Dictionary<string, object> root) return root;
        }
        catch (Exception e) when (e is StrictJson.Error or ArgumentException)
        {
            throw new Error(200, "malformed", e.Message);
        }
        throw new Error(200, "malformed", "no es un objeto");
    }

    static Error Malformed(string field) => new(200, "malformed", "falta " + field);

    static object Get(Dictionary<string, object> item, string key) => item.TryGetValue(key, out var value) ? value : null;

    static string Str(Dictionary<string, object> item, string key) => Get(item, key) as string;

    static int? Int(Dictionary<string, object> item, string key) =>
        Get(item, key) is double number && number == Math.Floor(number) && Math.Abs(number) <= int.MaxValue ? (int)number : null;

    static List<object> Array(Dictionary<string, object> item, string key) => Get(item, key) as List<object> ?? new List<object>();

    static Author ReadAuthor(object value) =>
        value is Dictionary<string, object> author ? new Author { id = Str(author, "id"), name = Str(author, "name") ?? "" } : null;

    static Scene ReadScene(Dictionary<string, object> scene) => new()
    {
        id = Str(scene, "id") ?? "",
        title = Str(scene, "title") ?? "",
        description = Str(scene, "description") ?? "",
        version = Int(scene, "version") ?? 0,
        author = ReadAuthor(Get(scene, "author")),
        remixable = Get(scene, "remixable") is true,
        remixOf = Str(scene, "remixOf"),
        catalog = Int(scene, "catalog") ?? 0,
        minApp = Str(scene, "minApp") ?? "",
        size = Get(scene, "size") is double size ? (long)size : 0,
        sha256 = Str(scene, "sha256") ?? "",
        publishedAt = Str(scene, "publishedAt") ?? "",
    };
}
