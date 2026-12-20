using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Abre NVIDIA Broadcast al arrancar el programa si no está ya abierto (lo que antes hacía
/// "Start MatteStudio.bat"), para que el acceso directo del instalador apunte directamente a
/// MatteStudio.exe. Broadcast es quien recorta a la persona de la webcam.
///
/// Espera a que Broadcast abra su servidor local (el puerto de <see cref="BroadcastCameras"/>)
/// antes de cargar la primera escena, porque <see cref="PersonCompositor"/> le habla en cuanto
/// arranca. Si Broadcast no está instalado en su ruta estándar, no hace nada.
/// Solo en el ejecutable: en el Editor no abre nada.
/// </summary>
public static class BroadcastLauncher
{
    const string ProcessName = "NVIDIA Broadcast"; // nombre del proceso, sin ".exe"
    const string ExeInProgramFiles = @"NVIDIA Corporation\NVIDIA Broadcast\NVIDIA Broadcast.exe";
    const int GatewayPort = 18100; // servidor local de Broadcast (http://127.0.0.1:18100/gateway)
    const int MaxWaitMs = 10000, PollMs = 250;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Launch()
    {
        if (Application.isEditor) return; // en el Editor se abre Broadcast a mano
        if (IsRunning()) return;

        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), ExeInProgramFiles);
        if (!File.Exists(exe))
        {
            Debug.Log($"BroadcastLauncher: no está \"{exe}\"; no se abre NVIDIA Broadcast.");
            return;
        }

        try
        {
            // Minimizado, como lo abría el .bat: solo hace falta que esté en marcha.
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized,
                WorkingDirectory = Path.GetDirectoryName(exe),
            };
            Process.Start(start)?.Dispose();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"BroadcastLauncher: no se ha podido abrir NVIDIA Broadcast ({e.Message}).");
            return;
        }

        // Bloquea el arranque como mucho MaxWaitMs: sin esta espera el primer intento de poner el
        // fondo verde fallaría porque Broadcast aún no responde.
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < MaxWaitMs && !GatewayListening())
            System.Threading.Thread.Sleep(PollMs);
        Debug.Log($"BroadcastLauncher: NVIDIA Broadcast abierto ({clock.ElapsedMilliseconds} ms de espera).");
    }

    static bool IsRunning()
    {
        Process[] found = Process.GetProcessesByName(ProcessName);
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    }

    // El puerto local acepta conexiones cuando Broadcast ya puede atender peticiones.
    static bool GatewayListening()
    {
        try
        {
            using var client = new TcpClient();
            return client.ConnectAsync("127.0.0.1", GatewayPort).Wait(PollMs) && client.Connected;
        }
        catch (Exception) { return false; } // conexión rechazada: aún no escucha
    }
}
