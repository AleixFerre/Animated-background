using UnityEditor;

namespace MatteStudio.EditorTools
{
    /// <summary>
    /// Turns off the Localization package's locale popup in the Game View.
    /// On Unity 6000.7 its static constructor reads EditorStyles.popup during the
    /// play-mode domain reload, before editor styles exist, and throws a
    /// NullReferenceException / TypeInitializationException every time Play is pressed.
    /// The app switches language from its own UI, so the popup is not needed.
    /// Runs on every editor load (outside play mode), so the pref is already off
    /// by the time play mode starts.
    /// </summary>
    [InitializeOnLoad]
    static class DisableGameViewLocaleMenu
    {
        // Same key as LocalizationEditorSettings.k_GameViewPref (internal in the package).
        const string k_GameViewPref = "Localization-ShowLocaleMenuInGameView";

        static DisableGameViewLocaleMenu()
        {
            if (EditorPrefs.GetBool(k_GameViewPref, true))
                EditorPrefs.SetBool(k_GameViewPref, false);
        }
    }
}
