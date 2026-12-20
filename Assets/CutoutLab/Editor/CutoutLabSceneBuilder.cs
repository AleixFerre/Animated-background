using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Crea Assets/Scenes/CutoutLab.unity: una cámara que solo borra a gris oscuro y el componente
// CutoutLab, que lo dibuja todo con IMGUI. No se añade a la lista de build (es una escena de pruebas
// del Editor; ver Assets/CutoutLab/README.md).
public static class CutoutLabSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/CutoutLab.unity";

    [MenuItem("Tools/Animated Background/Build Cutout Lab Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.08f, 0.09f);
        camera.cullingMask = 0;

        new GameObject("CutoutLab").AddComponent<CutoutLab>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"CutoutLabSceneBuilder: {ScenePath}");
    }
}
