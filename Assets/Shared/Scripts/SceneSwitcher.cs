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
/// Las escenas también se eligen con miniaturas en la Biblioteca del estudio (<see cref="ControlMenu"/>), que es
/// quien enseña el aviso con el nombre: solo en la ventana, no en la videollamada.
///
/// La escena del editor de escenas (<see cref="EditorSceneName"/>) va la última en la lista y no es un
/// fondo de los de la lista. Sirve para dos cosas:
///   - editar una escena de "Mis escenas" (<see cref="MyScenes"/>): se entra con <see cref="OpenEditor"/> y se
///     vuelve al fondo de antes con <see cref="ExitEditor"/>; mientras, las teclas no cambian de escena;
///   - enseñar una escena de "Mis escenas" o de "Comunidad" (las bajadas del Workshop, <see cref="CommunityScenes"/>)
///     como fondo (<see cref="PlayUserScene"/>), sin el panel del editor.
/// En el recorrido con las flechas, "Mis escenas" van detrás de los fondos de Matte Studio, y "Comunidad" detrás.
/// </summary>
// _instance lo pone Install en cada arranque.
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public sealed class SceneSwitcher : MonoBehaviour
{
    const string LastSceneKey = "AnimatedBackground.LastScene";

    /// <summary>La escena del editor de escenas (la última de la lista de build).</summary>
    public const string EditorSceneName = "SceneEditor";

    const string UserScenePrefix = "user:";

    static SceneSwitcher _instance;
    float _nextOpenForFile;
    // A dónde vuelve ExitEditor: una escena de "Mis escenas" (si no es null) o un fondo de la lista.
    static int _returnIndex;
    static string _returnUser;
    AsyncOperation loading;

    /// <summary>La escena de "Mis escenas" (o de "Comunidad", solo para enseñarla) que enseña (o edita) la escena del
    /// editor. Null: la decide el editor.</summary>
    public static string UserScene { get; private set; }

    /// <summary>La escena del editor se abre para editar (true) o solo para enseñar <see cref="UserScene"/>.</summary>
    public static bool Editing { get; private set; } = true;

    // Antes de cargar ninguna escena: al darle a Play en la escena del editor, se edita.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        UserScene = null;
        Editing = true;
        _returnUser = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<SceneSwitcher>() != null) return;
        var go = new GameObject(nameof(SceneSwitcher));
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<SceneSwitcher>();
        _returnIndex = 0;
        _returnUser = null;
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

    static bool InEditorScene => SceneManager.GetActiveScene().name == EditorSceneName;

    /// <summary>Está abierto el editor de escenas.</summary>
    public static bool InEditor => InEditorScene && Editing;

    /// <summary>El fondo es una escena de "Mis escenas" (<see cref="UserScene"/>).</summary>
    public static bool PlayingUserScene => InEditorScene && !Editing;

    /// <summary>
    /// Abre el editor de escenas con esa escena de "Mis escenas"; sin ninguna, la que se está viendo o, si el
    /// fondo es de Matte Studio, la última que se guardó (o una nueva). Al salir (<see cref="ExitEditor"/>) se
    /// vuelve a este fondo.
    /// </summary>
    public static void OpenEditor(string userScene = null)
    {
        if (_instance == null || EditorBuildIndex < 0) return;
        if (InEditor)
        {
            // Ya en el editor: pasa a editar esa otra (el editor guarda la de ahora al cerrarse).
            if (userScene == null || userScene == UserScene) return;
        }
        else if (PlayingUserScene)
        {
            _returnUser = UserScene;
            userScene ??= UserScene;
        }
        else
        {
            int current = SceneManager.GetActiveScene().buildIndex;
            _returnIndex = current >= 0 && current < SceneCount ? current : 0;
            _returnUser = null;
        }
        UserScene = userScene;
        Editing = true;
        _instance.LoadBuildIndex(EditorBuildIndex, reload: true);
    }

    /// <summary>Sale del editor de escenas al fondo que había antes de entrar.</summary>
    public static void ExitEditor()
    {
        if (_instance == null || !InEditor) return;
        if (_returnUser != null && UserSceneExists(_returnUser)) _instance.LoadUser(_returnUser);
        else _instance.Load(_returnIndex, force: true);
    }

    /// <summary>El editor dice qué escena está editando (la elige él si se abrió sin ninguna) o que la borró (null).</summary>
    public static void EditingScene(string userScene)
    {
        if (!InEditor) return;
        UserScene = userScene;
        if (userScene == null && _returnUser != null && !UserSceneExists(_returnUser)) _returnUser = null;
    }

    /// <summary>Enseña esa escena de "Mis escenas" o de las bajadas del Workshop como fondo (desde el estudio).</summary>
    public static void PlayUserScene(string id)
    {
        if (_instance != null && UserSceneExists(id)) _instance.LoadUser(id);
    }

    // Una escena de "Mis escenas" o de "Comunidad" (sus ids no se confunden: los de Comunidad llevan guiones).
    static bool UserSceneExists(string id) => MyScenes.Exists(id) || CommunityScenes.Exists(id);

    /// <summary>El título de una escena de "Mis escenas" o de las bajadas ("" si ya no está).</summary>
    public static string UserSceneTitle(string id) => MyScenes.Find(id)?.title ?? CommunityScenes.Find(id)?.title ?? "";

    /// <summary>Nombre del archivo de la escena (también el de su miniatura en Resources/Thumbnails).</summary>
    public static string SceneName(int buildIndex) =>
        System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(buildIndex));

    /// <summary>Nombre para enseñar en el estudio, en el idioma elegido: la clave "scene.&lt;archivo&gt;" de la
    /// tabla "UI" (<see cref="UiText"/>). Una escena sin traducir sale con el nombre del archivo.</summary>
    public static string DisplayName(int buildIndex)
    {
        string name = SceneName(buildIndex);
        return UiText.TryGet("scene." + name, out var display) ? display : name;
    }

    /// <summary>Siguiente (+1) o anterior (-1) fondo, como las flechas (desde el estudio). En el editor no hace nada.</summary>
    public static void Next(int direction)
    {
        if (_instance != null && !InEditor) _instance.Step(direction);
    }

    /// <summary>Carga la escena con ese índice de build (desde el estudio).</summary>
    public static void Select(int buildIndex)
    {
        if (_instance != null) _instance.Load(buildIndex);
    }

    void Start()
    {
        if (Application.isEditor) return;

        // Vuelve a la última escena elegida (si sigue existiendo en el build o en "Mis escenas").
        string last = PlayerPrefs.GetString(LastSceneKey, "");
        if (last.StartsWith(UserScenePrefix))
        {
            string id = last.Substring(UserScenePrefix.Length);
            if (UserSceneExists(id)) LoadUser(id);
            return;
        }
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
        // Un .matte abierto desde fuera (OpenedFiles): lo importa el editor de escenas. Los enlaces se bajan antes.
        OpenedFiles.DownloadLinks();
        if (OpenedFiles.Any && !InEditor && Time.unscaledTime >= _nextOpenForFile)
        {
            _nextOpenForFile = Time.unscaledTime + 3f; // mientras carga la escena del editor, no otra vez
            OpenEditor();
            return;
        }

        var keyboard = Keyboard.current;
        if (keyboard == null || InEditor || ControlMenu.Typing || SceneCount + MyScenes.All.Count + CommunityScenes.All.Count < 2)
            return;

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

    /// <summary>
    /// Siguiente (+1) o anterior (-1) escena, dando la vuelta al final de la lista: primero los fondos de
    /// Matte Studio, luego "Mis escenas" y luego "Comunidad".
    /// </summary>
    public void Step(int direction)
    {
        var users = new System.Collections.Generic.List<string>();
        foreach (var entry in MyScenes.All) users.Add(entry.id);
        foreach (var entry in CommunityScenes.All) users.Add(entry.id);
        int count = SceneCount + users.Count;
        int current = PlayingUserScene
            ? SceneCount + Mathf.Max(0, users.IndexOf(UserScene))
            : Mathf.Clamp(SceneManager.GetActiveScene().buildIndex, 0, SceneCount - 1);
        int next = ((current + direction) % count + count) % count;
        if (next < SceneCount) Load(next);
        else LoadUser(users[next - SceneCount]);
    }

    /// <summary>Carga el fondo con ese índice de build. Ignora pulsaciones mientras otra carga sigue en curso.</summary>
    public void Load(int buildIndex) => Load(buildIndex, false);

    void Load(int buildIndex, bool force)
    {
        if (Loading) return;
        if (buildIndex < 0 || buildIndex >= SceneCount) return;

        string name = SceneName(buildIndex);
        ShowName(DisplayName(buildIndex));

        if (!force && buildIndex == SceneManager.GetActiveScene().buildIndex) return;

        Remember(name);
        LoadBuildIndex(buildIndex);
    }

    // Una escena de "Mis escenas" como fondo: la escena del editor, sin el panel.
    void LoadUser(string id)
    {
        if (Loading || EditorBuildIndex < 0) return;
        ShowName(UserSceneTitle(id));
        if (PlayingUserScene && UserScene == id) return;
        Remember(UserScenePrefix + id);
        UserScene = id;
        Editing = false;
        LoadBuildIndex(EditorBuildIndex, reload: true);
    }

    static void ShowName(string name) =>
        ControlMenu.Toast($"{name}      {ControlMenu.KeyHint("← →")}  {UiText.Get("keys.change_scene")}      " +
                          $"{ControlMenu.KeyHint("Tab")}  {UiText.Get("keys.menu")}");

    static void Remember(string scene)
    {
        if (Application.isEditor) return;
        PlayerPrefs.SetString(LastSceneKey, scene);
        PlayerPrefs.Save();
    }

    bool Loading => loading != null && !loading.isDone;

    // reload: aunque ya sea la escena abierta (la del editor sirve para varias cosas).
    void LoadBuildIndex(int buildIndex, bool reload = false)
    {
        if (Loading || (!reload && buildIndex == SceneManager.GetActiveScene().buildIndex)) return;
        // Mientras carga, la escena actual sigue en pantalla y se guarda su última imagen para
        // fundirla sobre la nueva (SceneTransition).
        SceneTransition.BeginCapture();
        loading = SceneManager.LoadSceneAsync(buildIndex, LoadSceneMode.Single);
    }
}
