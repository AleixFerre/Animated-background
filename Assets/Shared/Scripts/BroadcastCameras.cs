using System;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Elige la cámara física que usa NVIDIA Broadcast, a través de su servidor local
/// (http://127.0.0.1:18100/gateway, JSON-RPC con las herramientas list_devices y
/// set_active_device). El programa sigue abriendo siempre "Camera (NVIDIA Broadcast)", así que el
/// recorte lo hace Broadcast con la cámara que se elija aquí.
/// </summary>
public static class BroadcastCameras
{
    const string Gateway = "http://127.0.0.1:18100/gateway";
    const int PreferredWidth = 1920, PreferredHeight = 1080, PreferredFps = 30;

    [Serializable]
    public class Resolution
    {
        public int width, height, frameRate;
    }

    [Serializable]
    public class Device
    {
        public string id, name;
        public bool active;
        public Resolution[] availableResolutions;
    }

    [Serializable] class DeviceList { public Device[] cameras; }
    [Serializable] class ListResult { public DeviceList structuredContent; public bool isError; }
    [Serializable] class ListResponse { public ListResult result; }
    [Serializable] class SetResult { public bool isError; }
    [Serializable] class SetResponse { public SetResult result; }

    /// <summary>Pide las cámaras a Broadcast. `done` recibe null si Broadcast no responde.</summary>
    public static void List(Action<Device[]> done)
    {
        Call("list_devices", "{\"kind\":\"camera\"}", 5, text =>
        {
            var response = Parse<ListResponse>(text);
            var cameras = response?.result?.structuredContent?.cameras;
            done(response?.result == null || response.result.isError ? null : cameras ?? Array.Empty<Device>());
        });
    }

    /// <summary>Hace que Broadcast use esta cámara (a 1080p30 si la cámara lo admite).</summary>
    public static void Activate(Device device, Action<bool> done)
    {
        var arguments = new StringBuilder("{\"kind\":\"camera\",\"deviceId\":\"").Append(Escape(device.id)).Append('"');
        if (device.availableResolutions != null &&
            Array.Exists(device.availableResolutions, r => r.width == PreferredWidth && r.height == PreferredHeight && r.frameRate == PreferredFps))
            arguments.Append($",\"width\":{PreferredWidth},\"height\":{PreferredHeight},\"frameRate\":{PreferredFps}");
        arguments.Append('}');

        Call("set_active_device", arguments.ToString(), 20, text =>
        {
            var response = Parse<SetResponse>(text);
            done(response?.result != null && !response.result.isError);
        });
    }

    internal static void Call(string tool, string argumentsJson, int timeoutSeconds, Action<string> done)
    {
        string body = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool +
                      "\",\"arguments\":" + argumentsJson + "}}";
        var request = new UnityWebRequest(Gateway, UnityWebRequest.kHttpVerbPOST)
        {
            uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)),
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = timeoutSeconds,
        };
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Accept", "application/json, text/event-stream");
        request.SendWebRequest().completed += _ =>
        {
            string text = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.text : null;
            request.Dispose();
            done(text);
        };
    }

    // La respuesta es JSON, o el mismo JSON dentro de un evento SSE ("data: {...}").
    internal static T Parse<T>(string text) where T : class
    {
        if (string.IsNullOrEmpty(text)) return null;
        int start = text.IndexOf('{'), end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try { return JsonUtility.FromJson<T>(text.Substring(start, end - start + 1)); }
        catch (ArgumentException) { return null; }
    }

    internal static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
