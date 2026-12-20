using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Crea las escenas de CutoutLab: una cámara que solo borra a gris oscuro y el componente CutoutLab,
// que lo dibuja todo con IMGUI.
//   Assets/Scenes/CutoutLab.unity           la actual y las tres candidatas
//   Assets/Scenes/CutoutLabModnetRvm.unity  RVM, MODNet mejorado y MODNet tal cual
// No se añaden a la lista de build (son escenas de pruebas del Editor; ver Assets/CutoutLab/README.md).
public static class CutoutLabSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/CutoutLab.unity";
    public const string ModnetRvmScenePath = "Assets/Scenes/CutoutLabModnetRvm.unity";

    [MenuItem("Tools/Animated Background/Build Cutout Lab Scenes")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildScene(ModnetRvmScenePath, CutoutLab.LabSet.ModnetVsRvm);
        BuildScene(ScenePath, CutoutLab.LabSet.All);
    }

    static void BuildScene(string path, CutoutLab.LabSet set)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.08f, 0.09f);
        camera.cullingMask = 0;

        new GameObject("CutoutLab").AddComponent<CutoutLab>().Set = set;

        EditorSceneManager.SaveScene(scene, path);
        Debug.Log($"CutoutLabSceneBuilder: {path}");
    }
}
