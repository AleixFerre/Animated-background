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
/// </summary>
// _instance lo pone Install en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class SceneSwitcher : MonoBehaviour
{
    const string LastSceneKey = "AnimatedBackground.LastScene";

    static SceneSwitcher _instance;
    AsyncOperation loading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<SceneSwitcher>() != null) return;
        var go = new GameObject(nameof(SceneSwitcher));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SceneSwitcher>();
        SceneManager.sceneLoaded += (_, _) => SceneTransition.BeginBlend();
    }

    public static int SceneCount => SceneManager.sceneCountInBuildSettings;

    /// <summary>Nombre del archivo de la escena (también el de su miniatura en Resources/Thumbnails).</summary>
    public static string SceneName(int buildIndex) =>
        System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(buildIndex));

    /// <summary>Nombre para enseñar en el menú.</summary>
    public static string DisplayName(int buildIndex)
    {
        string name = SceneName(buildIndex);
        return name switch
        {
            "AuroraLake" => "Aurora Lake",
            "FireflyForest" => "Firefly Forest",
            "NeonCity" => "Neon City",
            "FloatingIslands" => "Floating Islands",
            "Underwater" => "Underwater",
            "CozyRoom" => "Cozy Room",
            _ => name,
        };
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
        if (keyboard == null || SceneCount < 2) return;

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
        int current = Mathf.Max(0, SceneManager.GetActiveScene().buildIndex);
        Load(((current + direction) % SceneCount + SceneCount) % SceneCount);
    }

    /// <summary>Carga la escena con ese índice de build. Ignora pulsaciones mientras otra carga sigue en curso.</summary>
    public void Load(int buildIndex)
    {
        if (loading != null && !loading.isDone) return;
        if (buildIndex < 0 || buildIndex >= SceneCount) return;

        string name = SceneName(buildIndex);
        ControlMenu.Toast($"{DisplayName(buildIndex)}      {ControlMenu.KeyHint("← →")}  change scene      {ControlMenu.KeyHint("Tab")}  menu");

        if (buildIndex == SceneManager.GetActiveScene().buildIndex) return;

        if (!Application.isEditor)
        {
            PlayerPrefs.SetString(LastSceneKey, name);
            PlayerPrefs.Save();
        }
        // Mientras carga, la escena actual sigue en pantalla y se guarda su última imagen para
        // fundirla sobre la nueva (SceneTransition).
        SceneTransition.BeginCapture();
        loading = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
    }
}
