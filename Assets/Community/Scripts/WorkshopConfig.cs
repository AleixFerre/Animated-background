using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// El cliente OAuth de Google con el que la app inicia sesión en el Workshop (<see cref="GoogleSignIn"/>). Sale de
/// un solo sitio: <c>Assets/Community/Resources/WorkshopOAuth.json</c>, que NO va en el repositorio (.gitignore).
///
/// CÓMO SE RELLENA:
///   1. En Google Cloud Console › APIs y servicios › Credenciales › Crear credenciales › ID de cliente de OAuth,
///      tipo "App de escritorio". (Antes, la pantalla de consentimiento con los permisos openid y profile.)
///   2. Copia Assets/Community/WorkshopOAuth.example.json a Assets/Community/Resources/WorkshopOAuth.json y pon
///      en "clientId" el id de cliente (…apps.googleusercontent.com) y en "clientSecret" el secreto de cliente que
///      Google da a las apps de escritorio. Google dice que en una app instalada ese secreto no es confidencial
///      (cualquiera puede sacarlo del ejecutable), pero aun así no se sube al repositorio.
///   3. El mismo id de cliente va en GOOGLE_CLIENT_IDS de la API (Railway), para que acepte sus tokens.
/// En las compilaciones de CI lo escribe el workflow de release antes de compilar, desde los secretos
/// WORKSHOP_GOOGLE_CLIENT_ID y WORKSHOP_GOOGLE_CLIENT_SECRET (ver .github/SECRETS.md). Sin él, la app no ofrece iniciar sesión: se puede ver y descargar
/// la galería, pero no publicar ni denunciar.
/// </summary>
public static class WorkshopConfig
{
    /// <summary>El nombre en Resources (sin .json).</summary>
    public const string ResourceName = "WorkshopOAuth";

    static bool _loaded;
    static string _clientId, _clientSecret;

    /// <summary>El id de cliente de Google, o null si no está configurado.</summary>
    public static string GoogleClientId
    {
        get
        {
            Load();
            return _clientId;
        }
    }

    /// <summary>El secreto del cliente de escritorio, o null.</summary>
    public static string GoogleClientSecret
    {
        get
        {
            Load();
            return _clientSecret;
        }
    }

    /// <summary>Se puede iniciar sesión con Google.</summary>
    public static bool SignInConfigured => !string.IsNullOrEmpty(GoogleClientId);

    static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var asset = Resources.Load<TextAsset>(ResourceName);
        if (asset == null) return;
        (_clientId, _clientSecret) = Parse(asset.text);
        Resources.UnloadAsset(asset);
    }

    /// <summary>"clientId" y "clientSecret" de ese JSON; null los que falten o estén vacíos.</summary>
    public static (string clientId, string clientSecret) Parse(string json)
    {
        try
        {
            if (StrictJson.Parse(json) is Dictionary<string, object> root)
                return (Text(root, "clientId"), Text(root, "clientSecret"));
        }
        catch (StrictJson.Error e)
        {
            Debug.LogError($"WorkshopConfig: {ResourceName}.json no se puede leer: {e.Message}");
        }
        return (null, null);
    }

    static string Text(Dictionary<string, object> root, string key) =>
        root.TryGetValue(key, out var value) && value is string text && text.Trim().Length > 0 ? text.Trim() : null;
}
