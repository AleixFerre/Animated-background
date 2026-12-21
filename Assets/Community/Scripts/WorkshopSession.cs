using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>
/// La sesión del Workshop: lo que devuelve la API al iniciar sesión (<see cref="WorkshopApi.SignIn"/>), un token
/// suyo firmado que caduca solo a la hora y que la API no guarda en ningún sitio. De Google no se guarda nada.
///
/// En Windows se guarda en disco para no tener que volver a entrar en cada arranque (dentro de esa hora), cifrada
/// con DPAPI de Windows para el usuario actual (CryptProtectData): otro usuario del ordenador, o el mismo archivo
/// copiado a otro ordenador, no la puede leer. En macOS y Linux solo vive en memoria mientras la app está abierta.
/// El token no se escribe nunca en el registro.
/// </summary>
public sealed class WorkshopSession
{
    public string Token { get; }
    public DateTime ExpiresUtc { get; }
    /// <summary>El id público del autor ("a_…").</summary>
    public string AuthorId { get; }
    public string AuthorName { get; }

    public WorkshopSession(string token, DateTime expiresUtc, string authorId, string authorName)
    {
        Token = token;
        ExpiresUtc = expiresUtc;
        AuthorId = authorId ?? "";
        AuthorName = authorName ?? "";
    }

    // Un minuto de margen: mejor volver a entrar que mandar una sesión que caduca por el camino.
    public bool Expired(DateTime nowUtc) => nowUtc >= ExpiresUtc - TimeSpan.FromMinutes(1);

    public static WorkshopSession From(WorkshopApi.SignInResult result, DateTime nowUtc) =>
        new(result.token, nowUtc.AddSeconds(Math.Max(60, result.expiresIn)), result.author?.id, result.author?.name);

    /// <summary>Por si alguien la imprime: sin el token.</summary>
    public override string ToString() => $"WorkshopSession({AuthorId}, caduca {ExpiresUtc:o})";

    // ---------- en disco ----------

    public string Serialize() =>
        "{\"token\":" + WorkshopApi.JsonString(Token) +
        ",\"expires\":" + WorkshopApi.JsonString(ExpiresUtc.ToString("o", CultureInfo.InvariantCulture)) +
        ",\"authorId\":" + WorkshopApi.JsonString(AuthorId) +
        ",\"authorName\":" + WorkshopApi.JsonString(AuthorName) + "}";

    public static WorkshopSession Deserialize(string json)
    {
        try
        {
            if (StrictJson.Parse(json) is not Dictionary<string, object> root) return null;
            string Text(string key) => root.TryGetValue(key, out var value) ? value as string : null;
            if (Text("token") is not string token || token.Length == 0) return null;
            if (!DateTime.TryParse(Text("expires"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expires)) return null;
            return new WorkshopSession(token, expires.ToUniversalTime(), Text("authorId"), Text("authorName"));
        }
        catch (StrictJson.Error)
        {
            return null;
        }
    }

    /// <summary>Guarda la sesión cifrada en ese archivo (solo en Windows; en otros sistemas no hace nada).</summary>
    public static void Save(string path, WorkshopSession session)
    {
        if (!Dpapi.Available) return;
        var data = Dpapi.Protect(Encoding.UTF8.GetBytes(session.Serialize()));
        if (data == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, data);
        if (File.Exists(path)) File.Replace(temporary, path, null);
        else File.Move(temporary, path);
    }

    /// <summary>La sesión guardada en ese archivo, o null (no hay, no se puede descifrar o ha caducado).</summary>
    public static WorkshopSession Load(string path, DateTime nowUtc)
    {
        if (!Dpapi.Available || !File.Exists(path)) return null;
        try
        {
            var data = Dpapi.Unprotect(File.ReadAllBytes(path));
            var session = data == null ? null : Deserialize(Encoding.UTF8.GetString(data));
            if (session == null || session.Expired(nowUtc))
            {
                Forget(path);
                return null;
            }
            return session;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Forget(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Caduca sola en una hora.
        }
    }

    /// <summary>DPAPI de Windows (crypt32.dll), para el usuario actual.</summary>
    public static class Dpapi
    {
        public static bool Available => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        // Que el texto que se protege diga de quién es: otra app que use DPAPI no confunde sus datos con estos.
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Matte Studio Workshop session");

        public static byte[] Protect(byte[] data) => Run(data, true);
        public static byte[] Unprotect(byte[] data) => Run(data, false);

        static byte[] Run(byte[] data, bool protect)
        {
            var input = Pin(data, out var inputHandle);
            var entropy = Pin(Entropy, out var entropyHandle);
            var output = new Blob();
            try
            {
                bool ok = protect
                    ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output);
                if (!ok || output.Data == IntPtr.Zero) return null;
                var result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                return null;
            }
            finally
            {
                inputHandle.Free();
                entropyHandle.Free();
                if (output.Data != IntPtr.Zero)
                {
                    // Lo descifrado no se queda en memoria sin borrar.
                    var zeros = new byte[output.Size];
                    Marshal.Copy(zeros, 0, output.Data, output.Size);
                    LocalFree(output.Data);
                }
            }
        }

        static Blob Pin(byte[] data, out GCHandle handle)
        {
            handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            return new Blob { Size = data.Length, Data = handle.AddrOfPinnedObject() };
        }

        const int UiForbidden = 0x1; // CRYPTPROTECT_UI_FORBIDDEN

        [StructLayout(LayoutKind.Sequential)]
        struct Blob
        {
            public int Size;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CryptProtectData(ref Blob dataIn, string description, ref Blob entropy, IntPtr reserved,
            IntPtr prompt, int flags, ref Blob dataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved,
            IntPtr prompt, int flags, ref Blob dataOut);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr memory);
    }
}
