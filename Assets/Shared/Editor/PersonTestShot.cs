using System;
using System.IO;
using UnityEditor;

// Capturas para revisar el compuesto sin la cámara real. La captura de la Game view se hace
// con la CLI de Unity a Temp/shots/staging; Adopt la pasa a Temp/shots/prueba solo si en Play
// sale la persona de prueba y no hay ninguna webcam abierta (si no, la borra). El hook de
// imágenes de Claude deja ver Temp/shots/prueba sin preguntar; cualquier otra imagen pide permiso.
public static class PersonTestShot
{
    public const string Folder = "Temp/shots/prueba";

    public static string Adopt(string stagedPath)
    {
        var source = Path.GetFullPath(stagedPath);
        if (!File.Exists(source)) throw new FileNotFoundException("PersonTestShot: no existe la captura.", source);
        if (!EditorApplication.isPlaying || !(PersonCompositor.ShowingTestPerson || CutoutLab.ShowingTestPerson))
        {
            File.Delete(source);
            throw new InvalidOperationException("PersonTestShot: no sale la persona de prueba; borro la captura.");
        }

        Directory.CreateDirectory(Folder);
        var target = Path.GetFullPath(Path.Combine(Folder, Path.GetFileName(source)));
        if (File.Exists(target)) File.Delete(target);
        File.Move(source, target);
        return target;
    }
}
