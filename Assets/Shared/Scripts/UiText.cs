using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>
/// Los textos que se ven en la ventana, en el idioma elegido. Salen de la tabla de cadenas "UI"
/// del paquete Localization de Unity (Assets/Localization): inglés (el original), español,
/// portugués de Brasil y chino simplificado. Cómo cambiar o añadir una traducción: CONTRIBUTING.md.
///
/// El idioma al arrancar lo elige <see cref="MatteStudioLocaleSelector"/> (el último elegido en el menú
/// o, si no, el del sistema); en el menú (<see cref="ControlMenu"/>) se cambia con <see cref="Choose"/>.
/// El chino se pinta con Noto Sans SC, que Inter tiene de fuente de reserva (Resources/Fonts).
/// </summary>
public static class UiText
{
    /// <summary>Nombre de la tabla de cadenas con todos los textos de la interfaz.</summary>
    public const string Table = "UI";

    /// <summary>Clave de PlayerPrefs con el código del idioma elegido en el menú (p. ej. "pt-BR").</summary>
    public const string LanguagePrefKey = "MatteStudio.Language";

    // Los textos se piden sin esperar: la primera vez termina de cargar la configuración y la tabla.
    static bool Ready()
    {
        if (!LocalizationSettings.HasSettings) return false;
        var init = LocalizationSettings.InitializationOperation;
        if (!init.IsDone) init.WaitForCompletion();
        return init.IsValid() && LocalizationSettings.SelectedLocale != null;
    }

    /// <summary>El texto de esa clave en el idioma elegido; los {0}, {1}… se rellenan con <paramref name="args"/>.</summary>
    public static string Get(string key, params object[] args)
    {
        string text = TryGet(key, out var found) ? found : key;
        return args is { Length: > 0 } ? string.Format(CultureInfo.InvariantCulture, text, args) : text;
    }

    /// <summary>Como <see cref="Get"/>, pero dice si la clave existe (si falta en un idioma, sale en inglés).</summary>
    public static bool TryGet(string key, out string text)
    {
        text = null;
        if (!Ready()) return false;
        var entry = LocalizationSettings.StringDatabase.GetTableEntry(Table, key).Entry;
        if (entry == null || string.IsNullOrEmpty(entry.Value)) return false;
        text = entry.Value;
        return true;
    }

    /// <summary>Los idiomas disponibles, en el orden de la configuración.</summary>
    public static IReadOnlyList<Locale> Languages =>
        Ready() ? LocalizationSettings.AvailableLocales.Locales : System.Array.Empty<Locale>();

    /// <summary>El nombre del idioma en ese mismo idioma ("Español", "简体中文"…): la clave "language.name".</summary>
    public static string NativeName(Locale locale)
    {
        if (locale == null || !Ready()) return "";
        var entry = LocalizationSettings.StringDatabase.GetTableEntry(Table, "language.name", locale, FallbackBehavior.DontUseFallback).Entry;
        return entry != null && !string.IsNullOrEmpty(entry.Value) ? entry.Value : locale.LocaleName;
    }

    /// <summary>El idioma que se está usando.</summary>
    public static Locale Current => Ready() ? LocalizationSettings.SelectedLocale : null;

    /// <summary>Cambia el idioma y lo recuerda para los próximos arranques.</summary>
    public static void Choose(Locale locale)
    {
        if (locale == null || !Ready()) return;
        PlayerPrefs.SetString(LanguagePrefKey, locale.Identifier.Code);
        PlayerPrefs.Save();
        LocalizationSettings.SelectedLocale = locale;
    }
}
