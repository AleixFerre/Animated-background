using UnityEditor;

// Persona de prueba en el Editor (ver PersonCompositor): activada, Play empieza con Resources/TestPerson.png
// en vez de la webcam. Se aplica al entrar en Play.
static class PersonTestFeedMenu
{
    const string MenuPath = "Tools/Animated Background/Persona de prueba en el Editor";

    [MenuItem(MenuPath)]
    static void Toggle() =>
        EditorPrefs.SetBool(PersonCompositor.TestFeedPrefKey, !EditorPrefs.GetBool(PersonCompositor.TestFeedPrefKey, true));

    [MenuItem(MenuPath, true)]
    static bool Validate()
    {
        Menu.SetChecked(MenuPath, EditorPrefs.GetBool(PersonCompositor.TestFeedPrefKey, true));
        return true;
    }
}
