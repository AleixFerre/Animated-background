using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Iniciar sesión con Google como manda Google para apps de escritorio ("OAuth 2.0 for installed apps"): el
/// navegador del sistema, PKCE (S256) y la vuelta a 127.0.0.1 en un puerto al azar. La app nunca ve la
/// contraseña de Google; recibe un código, lo cambia en Google por el token de identidad (id_token) y ese token
/// se lo da a la API (POST /auth/google), que lo comprueba con las claves de Google y contesta con su propia
/// sesión (<see cref="WorkshopApi.SignIn"/>). Solo se piden los permisos <c>openid</c> y <c>profile</c>: el id de la
/// cuenta y el nombre. Ningún token de Google se guarda ni se escribe en el registro.
///
/// El id de cliente (y el "secreto" de cliente de escritorio, que Google no considera secreto pero aun así no va
/// en el repositorio) salen de <see cref="WorkshopConfig"/>.
///
/// Sin nada de Unity: quien la usa abre el navegador (<see cref="Begin"/> da la dirección) y espera
/// <see cref="Finish"/>.
/// </summary>
public sealed class GoogleSignIn : IDisposable
{
    public const string AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    public const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    public const string Scopes = "openid profile";

    /// <summary>No se pudo: cancelado en Google, tiempo agotado, respuesta rara…</summary>
    public sealed class Error : Exception
    {
        /// <summary>La persona dijo que no en la página de Google (o la cerró).</summary>
        public readonly bool Denied;

        public Error(string message, bool denied = false) : base(message) => Denied = denied;
    }

    /// <summary>Las páginas que ve la persona en el navegador al volver (texto ya traducido).</summary>
    public sealed class Pages
    {
        public string Title = "Matte Studio";
        public string Done = "You're signed in. You can close this tab and go back to Matte Studio.";
        public string Failed = "Sign-in was cancelled. You can close this tab.";
    }

    readonly string _clientId, _clientSecret;
    readonly IWorkshopTransport _transport;
    TcpListener _listener;
    string _verifier, _state;

    /// <summary>La dirección de vuelta (http://127.0.0.1:puerto/), válida tras <see cref="Begin"/>.</summary>
    public string RedirectUri { get; private set; }

    /// <param name="clientSecret">El "secreto" del cliente de escritorio, si Google lo pide (o null).</param>
    public GoogleSignIn(string clientId, string clientSecret, IWorkshopTransport transport)
    {
        if (string.IsNullOrEmpty(clientId)) throw new ArgumentException("sin id de cliente de Google");
        _clientId = clientId;
        _clientSecret = string.IsNullOrEmpty(clientSecret) ? null : clientSecret;
        _transport = transport;
    }

    /// <summary>Empieza a escuchar en 127.0.0.1 (puerto libre al azar) y devuelve la dirección de Google que hay
    /// que abrir en el navegador.</summary>
    public string Begin()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        RedirectUri = $"http://127.0.0.1:{port}/";
        _verifier = NewVerifier();
        _state = Base64Url(RandomBytes(16));
        return AuthorizationUrl(_clientId, RedirectUri, Challenge(_verifier), _state);
    }

    /// <summary>
    /// Espera a que el navegador vuelva con el código (como mucho <paramref name="timeout"/>), lo cambia por el
    /// id_token de Google y lo devuelve. Lanza <see cref="Error"/>, o OperationCanceledException si se cancela.
    /// </summary>
    public async Task<string> Finish(TimeSpan timeout, Pages pages, CancellationToken cancel)
    {
        if (_listener == null) throw new InvalidOperationException("primero Begin");
        string code;
        using (var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            timer.CancelAfter(timeout);
            try
            {
                code = await WaitForCode(pages ?? new Pages(), timer.Token);
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new Error("tiempo agotado esperando al navegador");
            }
            finally
            {
                StopListening();
            }
        }
        return await Exchange(code, cancel);
    }

    public void Dispose() => StopListening();

    void StopListening()
    {
        try
        {
            _listener?.Stop();
        }
        catch (SocketException)
        {
            // Ya estaba cerrado.
        }
        _listener = null;
    }

    // ---------- la vuelta del navegador ----------

    // Atiende conexiones hasta que llega la buena: GET /?state=…&code=… (o &error=…). Las demás (favicon, otra
    // pestaña, un state que no es el nuestro) reciben un 404 y se sigue esperando. Cada conexión va por su lado y
    // con su propio tiempo: los navegadores abren conexiones de más que no mandan nada, y no pueden tapar la buena.
    async Task<string> WaitForCode(Pages pages, CancellationToken cancel)
    {
        var done = new TaskCompletionSource<(RedirectKind Kind, string Value)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listener = _listener;
        using (cancel.Register(() =>
               {
                   done.TrySetCanceled();
                   StopListening();
               }))
        {
            _ = AcceptLoop(listener, pages, done);
            var (kind, value) = await done.Task;
            if (kind == RedirectKind.Code) return value;
            throw new Error("Google contestó: " + value, denied: value == "access_denied");
        }
    }

    async Task AcceptLoop(TcpListener listener, Pages pages, TaskCompletionSource<(RedirectKind, string)> done)
    {
        while (!done.Task.IsCompleted)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync();
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException or InvalidOperationException)
            {
                done.TrySetException(new Error("no se pudo esperar al navegador: " + e.Message));
                return;
            }
            _ = Handle(client, pages, done);
        }
    }

    async Task Handle(TcpClient client, Pages pages, TaskCompletionSource<(RedirectKind, string)> done)
    {
        using (client)
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        using (timeout.Token.Register(client.Close))
        {
            try
            {
                var stream = client.GetStream();
                var result = ParseRedirect(await ReadRequestTarget(stream, timeout.Token), _state);
                if (result.Kind == RedirectKind.Ignore || done.Task.IsCompleted)
                {
                    await Respond(stream, 404, pages.Title, "", timeout.Token);
                    return;
                }
                await Respond(stream, 200, pages.Title, result.Kind == RedirectKind.Code ? pages.Done : pages.Failed, timeout.Token);
                done.TrySetResult(result);
            }
            catch (Exception e) when (e is System.IO.IOException or ObjectDisposedException or SocketException or
                                          InvalidOperationException or OperationCanceledException)
            {
                // Esa conexión se cortó o no dijo nada a tiempo: se sigue esperando a otra.
            }
        }
    }

    public enum RedirectKind
    {
        /// <summary>No es la vuelta de esta petición: se ignora.</summary>
        Ignore,
        Code,
        Error,
    }

    /// <summary>Lee "GET /?state=…&amp;code=… HTTP/1.1" (el destino ya separado): el código, el error de Google o
    /// nada si no es la vuelta de esta petición (otra ruta o un state que no cuadra).</summary>
    public static (RedirectKind Kind, string Value) ParseRedirect(string target, string expectedState)
    {
        if (target == null) return (RedirectKind.Ignore, null);
        int question = target.IndexOf('?');
        string path = question < 0 ? target : target.Substring(0, question);
        if (path != "/") return (RedirectKind.Ignore, null);
        var query = ParseQuery(question < 0 ? "" : target.Substring(question + 1));
        if (!query.TryGetValue("state", out var state) || !FixedTimeEquals(state, expectedState)) return (RedirectKind.Ignore, null);
        if (query.TryGetValue("error", out var error)) return (RedirectKind.Error, error);
        if (query.TryGetValue("code", out var code) && code.Length > 0) return (RedirectKind.Code, code);
        return (RedirectKind.Ignore, null);
    }

    // La primera línea de la petición, sin pasar de 8 KB ni esperar más de lo que deje cancel.
    static async Task<string> ReadRequestTarget(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[8192];
        int total = 0;
        while (total < buffer.Length)
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer, total, buffer.Length - total, cancel);
            }
            catch (Exception e) when (e is System.IO.IOException or ObjectDisposedException)
            {
                return null;
            }
            if (read <= 0) break;
            total += read;
            int end = Array.IndexOf(buffer, (byte)'\n', 0, total);
            if (end < 0) continue;
            string line = Encoding.ASCII.GetString(buffer, 0, end).TrimEnd('\r');
            var parts = line.Split(' ');
            return parts.Length == 3 && parts[0] == "GET" && parts[2].StartsWith("HTTP/1.") ? parts[1] : null;
        }
        return null;
    }

    static async Task Respond(NetworkStream stream, int status, string title, string message, CancellationToken cancel)
    {
        string html = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + Html(title) + "</title>" +
                      "<style>body{font:18px/1.5 system-ui,sans-serif;background:#14161B;color:#E8E6E3;display:flex;" +
                      "align-items:center;justify-content:center;height:100vh;margin:0}p{max-width:32em;text-align:center}" +
                      "</style></head><body><p>" + Html(message) + "</p></body></html>";
        var body = Encoding.UTF8.GetBytes(html);
        string head = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\n" +
                      $"Content-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        try
        {
            var bytes = Encoding.ASCII.GetBytes(head);
            await stream.WriteAsync(bytes, 0, bytes.Length, cancel);
            await stream.WriteAsync(body, 0, body.Length, cancel);
        }
        catch (Exception e) when (e is System.IO.IOException or ObjectDisposedException)
        {
            // El navegador ya se fue; da igual.
        }
    }

    // ---------- el cambio del código por el token ----------

    async Task<string> Exchange(string code, CancellationToken cancel)
    {
        var response = await _transport.Send(new WorkshopRequest
        {
            Method = "POST",
            Url = TokenEndpoint,
            Body = Encoding.ASCII.GetBytes(TokenRequestBody(_clientId, _clientSecret, code, _verifier, RedirectUri)),
            ContentType = "application/x-www-form-urlencoded",
        }, cancel);
        cancel.ThrowIfCancellationRequested();
        if (response.Status == 0) throw new Error("sin conexión con Google: " + response.NetworkError);
        return ReadIdToken(response.Status, response.Text);
    }

    /// <summary>El cuerpo (x-www-form-urlencoded) de la petición a <see cref="TokenEndpoint"/>.</summary>
    public static string TokenRequestBody(string clientId, string clientSecret, string code, string verifier, string redirectUri)
    {
        var form = new StringBuilder()
            .Append("grant_type=authorization_code")
            .Append("&code=").Append(Uri.EscapeDataString(code))
            .Append("&client_id=").Append(Uri.EscapeDataString(clientId))
            .Append("&redirect_uri=").Append(Uri.EscapeDataString(redirectUri))
            .Append("&code_verifier=").Append(Uri.EscapeDataString(verifier));
        if (!string.IsNullOrEmpty(clientSecret)) form.Append("&client_secret=").Append(Uri.EscapeDataString(clientSecret));
        return form.ToString();
    }

    /// <summary>El id_token de la respuesta de Google. Lanza <see cref="Error"/> (sin copiar la respuesta: podría
    /// llevar tokens).</summary>
    public static string ReadIdToken(long status, string json)
    {
        Dictionary<string, object> root = null;
        try
        {
            root = StrictJson.Parse(json ?? "") as Dictionary<string, object>;
        }
        catch (StrictJson.Error)
        {
            // Se trata abajo.
        }
        if (status >= 200 && status < 300 && root != null && root.TryGetValue("id_token", out var token) && token is string idToken &&
            idToken.Length > 0)
            return idToken;
        string error = root != null && root.TryGetValue("error", out var e) && e is string text ? text : "respuesta rara";
        throw new Error($"Google no dio el token ({status}, {error})");
    }

    // ---------- PKCE (RFC 7636) ----------

    /// <summary>La dirección de Google para iniciar sesión.</summary>
    public static string AuthorizationUrl(string clientId, string redirectUri, string challenge, string state) =>
        AuthorizationEndpoint +
        "?client_id=" + Uri.EscapeDataString(clientId) +
        "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
        "&response_type=code" +
        "&scope=" + Uri.EscapeDataString(Scopes) +
        "&code_challenge=" + Uri.EscapeDataString(challenge) +
        "&code_challenge_method=S256" +
        "&state=" + Uri.EscapeDataString(state) +
        "&prompt=select_account";

    /// <summary>Un code_verifier nuevo: 32 bytes al azar en base64url (43 caracteres).</summary>
    public static string NewVerifier() => Base64Url(RandomBytes(32));

    /// <summary>El code_challenge S256 de ese verifier: base64url(SHA-256(verifier)).</summary>
    public static string Challenge(string verifier)
    {
        using var sha = SHA256.Create();
        return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
    }

    public static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static byte[] RandomBytes(int count)
    {
        var bytes = new byte[count];
        using var random = RandomNumberGenerator.Create();
        random.GetBytes(bytes);
        return bytes;
    }

    static Dictionary<string, string> ParseQuery(string query)
    {
        var values = new Dictionary<string, string>();
        foreach (var pair in query.Split('&'))
        {
            if (pair.Length == 0) continue;
            int equals = pair.IndexOf('=');
            string key = Decode(equals < 0 ? pair : pair.Substring(0, equals));
            string value = equals < 0 ? "" : Decode(pair.Substring(equals + 1));
            values.TryAdd(key, value); // el primero manda
        }
        return values;
    }

    static string Decode(string text)
    {
        try
        {
            return Uri.UnescapeDataString(text.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return "";
        }
    }

    static bool FixedTimeEquals(string a, string b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
        return diff == 0;
    }

    static string Html(string text) =>
        (text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
