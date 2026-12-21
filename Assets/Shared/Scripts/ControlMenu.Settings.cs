using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

// La sección Ajustes del estudio (ver ControlMenu.cs): una fila por ajuste, con su nombre y una explicación a la
// izquierda y los botones a la derecha. Se guardan al momento.
//   - Idioma: cada uno con su nombre en su idioma ("Español", "简体中文"…, la clave "language.name" de cada tabla), así
//     se encuentra el propio aunque no se entienda el que está puesto.
//   - Al cerrar la ventana: minimizar (el fondo sigue en la llamada) o salir (<see cref="CloseToBackground"/>).
//   - Mostrar u ocultar el estudio: Tab.
//   - La versión y "Salir", que cierra Matte Studio de verdad aunque la X solo minimice.
public sealed partial class ControlMenu
{
    readonly List<(Image frame, Text label, Locale locale)> _languageButtons = new();
    readonly List<(Image frame, Text label, bool minimize)> _closeButtons = new();

    void BuildSettings(RectTransform root)
    {
        SectionHeader(root, () => UiText.Get("nav.settings"), () => UiText.Get("settings.subtitle"));
        var area = Fill(root, "Ajustes", HeaderHeight + 10f, 0f);
        var (_, list) = ScrollList(area, "Lista", 8f);

        var languages = SettingRow(list, () => UiText.Get("settings.language"), () => UiText.Get("settings.language_hint"));
        foreach (var locale in UiText.Languages)
        {
            var captured = locale;
            var (frame, label) = RowButton(languages, UiText.NativeName(locale), () => UiText.Choose(captured), color: ButtonColor);
            _languageButtons.Add((frame, label, locale));
        }
        RefreshLanguages();

        var close = SettingRow(list, () => UiText.Get("close.title"), () => UiText.Get("close.hint"));
        foreach (bool minimize in new[] { true, false })
        {
            var (frame, label) = LocalizedButton(close, () => UiText.Get(minimize ? "close.minimize" : "close.quit"), () =>
            {
                CloseToBackground.MinimizeOnClose = minimize;
                RefreshCloseSetting();
            }, color: ButtonColor);
            _closeButtons.Add((frame, label, minimize));
        }
        RefreshCloseSetting();

        var toggle = SettingRow(list, () => UiText.Get("settings.toggle_studio"), () => UiText.Get("settings.toggle_studio_hint"));
        var key = Box("Tab", toggle, ButtonColor);
        key.gameObject.AddComponent<LayoutElement>().preferredWidth = 48f;
        Label(key, "Tab", 12, TextAnchor.MiddleCenter, TextColor, strong: true);

        var about = SettingRow(list, () => "Matte Studio " + Application.version, () => UiText.Get("settings.version_hint"));
        LocalizedButton(about, () => UiText.Get("settings.quit"), CloseToBackground.Quit, color: ButtonColor);
    }

    void OpenSettings()
    {
        RefreshLanguages();
        RefreshCloseSetting();
    }

    void SettingsLanguageChanged() => RefreshLanguages();

    // Una fila de ajuste: nombre y explicación a la izquierda; devuelve la fila de la derecha, para los botones.
    RectTransform SettingRow(RectTransform parent, Func<string> title, Func<string> hint)
    {
        var row = Box("Ajuste", parent, Raised);
        Stretch(row);
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 58f;

        var name = Localized(Label(Strip(row, "Nombre", 12f, 18f), "", 13, TextAnchor.MiddleLeft, TextColor, strong: true), title);
        name.rectTransform.offsetMin = new Vector2(16f, 0f);
        var text = Localized(Label(Strip(row, "Explicación", 31f, 16f), "", 11, TextAnchor.MiddleLeft, Muted), hint);
        text.rectTransform.offsetMin = new Vector2(16f, 0f);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;

        var controls = new GameObject("Botones", typeof(RectTransform)).GetComponent<RectTransform>();
        controls.SetParent(row, false);
        Place(controls, new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(420f, 28f));
        var layout = controls.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 6f;
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        return controls;
    }

    void RefreshLanguages()
    {
        var current = UiText.Current;
        foreach (var (frame, label, locale) in _languageButtons) Paint(frame, label, locale == current, ButtonColor);
    }

    void RefreshCloseSetting()
    {
        bool minimize = CloseToBackground.MinimizeOnClose;
        foreach (var (frame, label, option) in _closeButtons) Paint(frame, label, option == minimize, ButtonColor);
    }
}
