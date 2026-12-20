using System;
using System.Globalization;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Cliente del backend de Matte Studio (el Workshop): <see cref="BaseUrl"/>, código en el repositorio
/// privado AleixFerre/MatteStudio-API.
///
/// Railway duerme el servicio entero (la API y su base de datos) cuando nadie lo usa. La primera
/// petición lo despierta y, mientras arranca, el servidor contesta 503 (o el proxy de Railway 502 / 504).
/// Eso no es un error para el usuario: <see cref="Get"/> lo vuelve a intentar en silencio, sin avisos,
/// esperando cada vez más (0,5 s, 1 s, 2 s, 4 s y luego 5 s entre intentos, o lo que diga Retry-After)
/// durante como mucho <see cref="WakeSeconds"/>. Cualquier otra respuesta (200, 404, 500…) o un fallo de
/// red se devuelve a la primera.
/// </summary>
public static class MatteStudioApi
{
    public const string BaseUrl = "https://mattestudio-api-production.up.railway.app";

    /// <summary>Cuánto se espera, como mucho, a que el servidor despierte.</summary>
    public const float WakeSeconds = 45f;

    const int RequestTimeoutSeconds = 20;
    const float FirstWait = 0.5f, MaxWait = 5f;

    /// <summary>Lo que contestó el servidor. <see cref="Status"/> es 0 si no hubo respuesta (sin red).</summary>
    public readonly struct Response
    {
        public readonly long Status;
        public readonly string Text;
        public readonly string Error;

        public Response(long status, string text, string error)
        {
            Status = status;
            Text = text;
            Error = error;
        }

        public bool Ok => Status >= 200 && Status < 300;
    }

    /// <summary>GET a la API, p. ej. <c>await MatteStudioApi.Get("/health")</c>. No lanza por fallos de red ni
    /// de HTTP: mira <see cref="Response.Ok"/> y <see cref="Response.Status"/>.</summary>
    public static Awaitable<Response> Get(string path, CancellationToken cancel = default) =>
        GetUrl(BaseUrl + path, WakeSeconds, cancel);

    // Separado de Get para poder probarlo contra otro servidor.
    internal static async Awaitable<Response> GetUrl(string url, float wakeSeconds, CancellationToken cancel)
    {
        float deadline = Time.realtimeSinceStartup + wakeSeconds;
        float wait = FirstWait;
        while (true)
        {
            Response response;
            float? retryAfter;
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = RequestTimeoutSeconds;
                await request.SendWebRequest();
                cancel.ThrowIfCancellationRequested();
                response = new Response(request.responseCode, request.downloadHandler?.text,
                    request.result == UnityWebRequest.Result.Success ? null : request.error);
                retryAfter = RetryAfter(request.GetResponseHeader("Retry-After"));
            }

            if (!Waking(response.Status)) return response;
            float delay = Mathf.Min(retryAfter ?? wait, MaxWait);
            if (Time.realtimeSinceStartup + delay > deadline) return response; // no ha despertado: se rinde
            await Wait(delay, cancel);
            wait = Mathf.Min(wait * 2f, MaxWait);
        }
    }

    // El servicio está despertando (o su proxy aún no tiene a quién pasar la petición).
    static bool Waking(long status) => status is 502 or 503 or 504;

    // Retry-After en segundos ("3"); la forma con fecha no la usa nadie aquí.
    static float? RetryAfter(string header) =>
        float.TryParse(header, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) && seconds >= 0f
            ? seconds
            : null;

    // Con el reloj real: sigue contando aunque el juego vaya en pausa (Time.timeScale = 0).
    static async Awaitable Wait(float seconds, CancellationToken cancel)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) await Awaitable.NextFrameAsync(cancel);
    }
}
