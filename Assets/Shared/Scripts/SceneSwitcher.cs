using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Cambia de fondo con el teclado. Se crea solo al arrancar cualquier escena y sobrevive
/// a los cambios de escena, así que no hace falta añadirlo a ninguna.
///
///   → / Espacio / AvPág   siguiente escena
///   ← / RePág             escena anterior
///   1 … 9                 escena n.º N de la lista de build
///
/// Recorre las escenas de File › Build Profiles en su orden. En el ejecutable recuerda la
/// última escena elegida y vuelve a ella al arrancar; en el Editor no, para que Play abra
/// siempre la escena que tienes abierta.
///
/// El cambio es un fundido rápido (0,35 s) hecho en la imagen que sale por
/// la cámara virtual: ver <see cref="SceneTransition"/>.
///
/// Las escenas también se eligen con miniaturas en el menú (<see cref="ControlMenu"/>), que es
/// quien enseña el aviso con el nombre: solo en la ventana, no en la videollamada.
///
/// La escena del editor de escenas (<see cref="EditorSceneName"/>) va la última en la lista y no es un
/// fondo: no entra en el recorrido ni en el menú, y mientras está abierta las teclas no cambian de escena.
/// Se entra con <see cref="OpenEditor"/> y se vuelve al fondo de antes con <see cref="ExitEditor"/>.
/// </summary>
// _instance lo pone Install en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class SceneSwitcher : MonoBehaviour
{
    const string LastSceneKey = "AnimatedBackground.LastScene";

    /// <summary>La escena del editor de escenas (la última de la lista de build).</summary>
    public const string EditorSceneName = "SceneEditor";

    static SceneSwitcher _instance;
    static int _returnIndex;
    AsyncOperation loading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<SceneSwitcher>() != null) return;
        var go = new GameObject(nameof(SceneSwitcher));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SceneSwitcher>();
        _returnIndex = 0;
        SceneManager.sceneLoaded += (_, _) => SceneTransition.BeginBlend();
    }

    /// <summary>Cuántos fondos hay: las escenas de la lista de build menos la del editor.</summary>
    public static int SceneCount => EditorBuildIndex >= 0 ? EditorBuildIndex : SceneManager.sceneCountInBuildSettings;

    // La escena del editor si está (la última de la lista); si no, -1.
    static int EditorBuildIndex
    {
        get
        {
            int last = SceneManager.sceneCountInBuildSettings - 1;
            return last >= 0 && SceneName(last) == EditorSceneName ? last : -1;
        }
    }

    /// <summary>Está abierto el editor de escenas.</summary>
    public static bool InEditor => SceneManager.GetActiveScene().name == EditorSceneName;

    /// <summary>Abre el editor de escenas; al salir (<see cref="ExitEditor"/>) se vuelve a este fondo.</summary>
    public static void OpenEditor()
    {
        if (_instance == null || InEditor || EditorBuildIndex < 0) return;
        int current = SceneManager.GetActiveScene().buildIndex;
        _returnIndex = current >= 0 && current < SceneCount ? current : 0;
        _instance.LoadBuildIndex(EditorBuildIndex);
    }

    /// <summary>Sale del editor de escenas al fondo que había antes de entrar.</summary>
    public static void ExitEditor()
    {
        if (_instance != null && InEditor) _instance.Load(_returnIndex);
    }

    /// <summary>Nombre del archivo de la escena (también el de su miniatura en Resources/Thumbnails).</summary>
    public static string SceneName(int buildIndex) =>
        System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(buildIndex));

    /// <summary>Nombre para enseñar en el menú, en el idioma elegido: la clave "scene.&lt;archivo&gt;" de la
    /// tabla "UI" (<see cref="UiText"/>). Una escena sin traducir sale con el nombre del archivo.</summary>
    public static string DisplayName(int buildIndex)
    {
        string name = SceneName(buildIndex);
        return UiText.TryGet("scene." + name, out var display) ? display : name;
    }

    /// <summary>Carga la escena con ese índice de build (desde el menú).</summary>
    public static void Select(int buildIndex)
    {
        if (_instance != null) _instance.Load(buildIndex);
    }

    void Start()
    {
        if (Application.isEditor) return;

        // Vuelve a la última escena elegida (si sigue existiendo en el build).
        string last = PlayerPrefs.GetString(LastSceneKey, "");
        if (string.IsNullOrEmpty(last) || last == SceneManager.GetActiveScene().name) return;
        for (int i = 0; i < SceneCount; i++)
        {
            if (SceneName(i) != last) continue;
            Load(i);
            return;
        }
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || SceneCount < 2 || InEditor) return;

        if (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame ||
            keyboard.pageDownKey.wasPressedThisFrame)
        {
            Step(+1);
            return;
        }
        if (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.pageUpKey.wasPressedThisFrame)
        {
            Step(-1);
            return;
        }

        for (int n = 1; n <= 9 && n <= SceneCount; n++)
        {
            if (keyboard[Key.Digit1 + (n - 1)].wasPressedThisFrame ||
                keyboard[Key.Numpad1 + (n - 1)].wasPressedThisFrame)
            {
                Load(n - 1);
                return;
            }
        }
    }

    /// <summary>Siguiente (+1) o anterior (-1) escena, dando la vuelta al final de la lista.</summary>
    public void Step(int direction)
    {
        int current = Mathf.Clamp(SceneManager.GetActiveScene().buildIndex, 0, SceneCount - 1);
        Load(((current + direction) % SceneCount + SceneCount) % SceneCount);
    }

    /// <summary>Carga el fondo con ese índice de build. Ignora pulsaciones mientras otra carga sigue en curso.</summary>
    public void Load(int buildIndex)
    {
        if (Loading) return;
        if (buildIndex < 0 || buildIndex >= SceneCount) return;

        string name = SceneName(buildIndex);
        ControlMenu.Toast($"{DisplayName(buildIndex)}      {ControlMenu.KeyHint("← →")}  {UiText.Get("keys.change_scene")}      " +
                          $"{ControlMenu.KeyHint("Tab")}  {UiText.Get("keys.menu")}");

        if (buildIndex == SceneManager.GetActiveScene().buildIndex) return;

        if (!Application.isEditor)
        {
            PlayerPrefs.SetString(LastSceneKey, name);
            PlayerPrefs.Save();
        }
        LoadBuildIndex(buildIndex);
    }

    bool Loading => loading != null && !loading.isDone;

    void LoadBuildIndex(int buildIndex)
    {
        if (Loading || buildIndex == SceneManager.GetActiveScene().buildIndex) return;
        // Mientras carga, la escena actual sigue en pantalla y se guarda su última imagen para
        // fundirla sobre la nueva (SceneTransition).
        SceneTransition.BeginCapture();
        loading = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
    }
}
