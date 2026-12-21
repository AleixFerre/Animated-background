using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Cliente del backend de Matte Studio (el Workshop): <see cref="BaseUrl"/>, código en el repositorio
/// privado AleixFerre/MatteStudio-API.
///
/// Las rutas y la forma de las respuestas están en <see cref="WorkshopApi"/> (sin nada de Unity, para poder
/// probarlo fuera); aquí está quien manda las peticiones de verdad, con UnityWebRequest (<see cref="Transport"/>),
/// y el cliente que usa la app (<see cref="Client"/>).
///
/// Railway duerme el servicio entero (la API y su base de datos) cuando nadie lo usa. La primera
/// petición lo despierta y, mientras arranca, el servidor contesta 503 (o el proxy de Railway 502 / 504).
/// Eso no es un error para el usuario: <see cref="WorkshopApi"/> lo vuelve a intentar en silencio, sin avisos,
/// esperando cada vez más (0,5 s, 1 s, 2 s, 4 s y luego 5 s entre intentos, o lo que diga Retry-After)
/// durante como mucho <see cref="WakeSeconds"/>. Cualquier otra respuesta (200, 404, 500…) o un fallo de
/// red se devuelve a la primera. Los envíos (POST) no se repiten con 504 (podrían haberse guardado ya).
/// </summary>
// _client se crea al pedirlo; ResetStatics lo quita en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MatteStudioApi
{
    public const string BaseUrl = "https://mattestudio-api-production.up.railway.app";

    /// <summary>Cuánto se espera, como mucho, a que el servidor despierte.</summary>
    public const float WakeSeconds = 45f;

    const int RequestTimeoutSeconds = 20;

    static WorkshopApi _client;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => _client = null;

    /// <summary>El cliente de la API para toda la app.</summary>
    public static WorkshopApi Client =>
        _client ??= new WorkshopApi(BaseUrl, Transport.Instance, Wait, () => Time.realtimeSinceStartupAsDouble) { WakeSeconds = WakeSeconds };

    /// <summary>GET /health, p. ej. <c>await MatteStudioApi.Health()</c>: true si la API y su base de datos
    /// responden (despertándolas si dormían). No lanza por fallos de red ni de HTTP.</summary>
    public static Task<bool> Health(CancellationToken cancel = default) => Client.Health(cancel);

    /// <summary>Las peticiones con UnityWebRequest (en el hilo principal, como pide Unity).</summary>
    public sealed class Transport : IWorkshopTransport
    {
        public static readonly Transport Instance = new();

        public async Task<WorkshopResponse> Send(WorkshopRequest request, CancellationToken cancel)
        {
            using var web = new UnityWebRequest(request.Url, request.Method) { downloadHandler = new DownloadHandlerBuffer() };
            if (request.Body != null)
            {
                web.uploadHandler = new UploadHandlerRaw(request.Body) { contentType = request.ContentType ?? "application/octet-stream" };
                web.SetRequestHeader("Content-Type", request.ContentType ?? "application/octet-stream");
            }
            if (!string.IsNullOrEmpty(request.Bearer)) web.SetRequestHeader("Authorization", "Bearer " + request.Bearer);
            web.timeout = RequestTimeoutSeconds;
            using (cancel.Register(web.Abort))
                await web.SendWebRequest();
            cancel.ThrowIfCancellationRequested();
            // Sin respuesta (sin red, DNS, tiempo agotado): estado 0. Con respuesta, aunque sea 4xx o 5xx, el cuerpo.
            bool answered = web.result is UnityWebRequest.Result.Success or UnityWebRequest.Result.ProtocolError;
            return new WorkshopResponse(answered ? web.responseCode : 0, answered ? web.downloadHandler.data : null,
                web.GetResponseHeader("Retry-After"), answered ? null : web.error);
        }
    }

    // Con el reloj real: sigue contando aunque el juego vaya en pausa (Time.timeScale = 0).
    static async Task Wait(float seconds, CancellationToken cancel)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) await Awaitable.NextFrameAsync(cancel);
    }
}
