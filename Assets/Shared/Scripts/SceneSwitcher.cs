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
/// Spout: ver <see cref="SceneTransition"/>.
///
/// El aviso con el nombre de la escena se pinta con OnGUI en la ventana de Unity, no en la
/// RenderTexture, así que no sale por Spout ni en la videollamada.
/// </summary>
public sealed class SceneSwitcher : MonoBehaviour
{
    const string LastSceneKey = "AnimatedBackground.LastScene";
    const float ToastSeconds = 2.5f;

    AsyncOperation loading;
    float toastUntil;
    string toastText;
    GUIStyle toastStyle;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<SceneSwitcher>() != null) return;
        var go = new GameObject(nameof(SceneSwitcher));
        DontDestroyOnLoad(go);
        go.AddComponent<SceneSwitcher>();
        SceneManager.sceneLoaded += (_, _) => SceneTransition.BeginBlend();
    }

    static int SceneCount => SceneManager.sceneCountInBuildSettings;

    static string SceneName(int buildIndex) =>
        System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(buildIndex));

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
        toastText = $"{buildIndex + 1}/{SceneCount}  {name}      ← →  cambiar";
        toastUntil = Time.unscaledTime + ToastSeconds;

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

    void OnGUI()
    {
        if (Time.unscaledTime > toastUntil || string.IsNullOrEmpty(toastText)) return;

        toastStyle ??= new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(12, Screen.height / 24),
            padding = new RectOffset(12, 12, 6, 6),
        };
        var size = toastStyle.CalcSize(new GUIContent(toastText));
        var rect = new Rect((Screen.width - size.x) * 0.5f, Screen.height - size.y - 12f, size.x, size.y);

        // Se desvanece en el último medio segundo.
        var color = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((toastUntil - Time.unscaledTime) / 0.5f));
        GUI.Box(rect, toastText, toastStyle);
        GUI.color = color;
    }
}
