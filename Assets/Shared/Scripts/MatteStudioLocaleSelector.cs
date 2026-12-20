using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

/// <summary>
/// Elige el idioma al arrancar (está en los Startup Selectors de Assets/Localization/Localization
/// Settings): el último elegido en el menú (<see cref="UiText.LanguagePrefKey"/>) o, si no, el del
/// sistema cuando es uno de los nuestros. Cualquier portugués usa pt-BR; el chino, solo el simplificado
/// (zh-Hans, zh-CN, zh-SG). Si devuelve null, el siguiente selector pone el inglés.
/// </summary>
[Serializable]
public sealed class MatteStudioLocaleSelector : IStartupLocaleSelector
{
    public Locale GetStartupLocale(ILocalesProvider availableLocales)
    {
        string saved = PlayerPrefs.GetString(UiText.LanguagePrefKey, "");
        if (saved.Length > 0 && availableLocales.GetLocale(saved) is { } chosen) return chosen;

        string code = FromCulture(CultureInfo.CurrentUICulture.Name) ?? FromSystemLanguage(Application.systemLanguage);
        return code != null ? availableLocales.GetLocale(code) : null;
    }

    /// <summary>Código de nuestro idioma para una cultura ("pt-PT" → "pt-BR"), o null si no la tenemos.</summary>
    public static string FromCulture(string culture)
    {
        if (string.IsNullOrEmpty(culture)) return null;
        string c = culture.Replace('_', '-').ToLowerInvariant();
        if (c == "en" || c.StartsWith("en-")) return "en";
        if (c == "es" || c.StartsWith("es-")) return "es";
        if (c == "pt" || c.StartsWith("pt-")) return "pt-BR";
        if (c == "zh-hans" || c.StartsWith("zh-hans-") || c == "zh-cn" || c == "zh-sg" || c == "zh-chs") return "zh-Hans";
        return null;
    }

    static string FromSystemLanguage(SystemLanguage language) => language switch
    {
        SystemLanguage.English => "en",
        SystemLanguage.Spanish => "es",
        SystemLanguage.Portuguese => "pt-BR",
        SystemLanguage.ChineseSimplified => "zh-Hans",
        _ => null,
    };
}
