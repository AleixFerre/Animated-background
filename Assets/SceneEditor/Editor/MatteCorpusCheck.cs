using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pasa el corpus de archivos .matte (tests/matte-corpus, en la raíz del repositorio) por
/// <see cref="MattePackage.Load"/>, como al importar uno, y compara cada resultado con el de expected.json: "ok" o
/// el <see cref="MattePackage.Problem"/> en snake_case (invalid, too_big, newer). En los buenos compara también lo
/// que se lee (título, piezas, animaciones, entorno, campo de visión). La API del Workshop pasa el mismo corpus:
/// si los dos no opinan igual sobre un archivo, falla uno de los dos. Los casos "pending" (la firma, que aún no
/// está hecha) se saltan.
///
/// No hay paquete de pruebas en el proyecto, así que es un comando: desde el menú, o en batchmode, que sale con 0 si
/// todo cuadra y con 1 si no:
///   Unity -batchmode -quit -projectPath . -executeMethod MatteCorpusCheck.RunFromCommandLine -logFile log.txt
/// Si cambia una regla del formato, cambia a la vez aquí (C#), en la API y en tests/matte-corpus/generate.py.
/// </summary>
public static class MatteCorpusCheck
{
    const string CatalogPath = "Assets/SceneEditor/Catalog/PieceCatalog.asset";

    [MenuItem("Tools/Animated Background/Check matte corpus")]
    static void RunFromMenu() => Run();

    public static void RunFromCommandLine() => EditorApplication.Exit(Run() ? 0 : 1);

    /// <summary>True si todos los archivos dan lo que dice expected.json. El resultado sale en la consola.</summary>
    public static bool Run()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<PieceCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogError($"MatteCorpusCheck: no está el catálogo ({CatalogPath}).");
            return false;
        }
        string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "tests", "matte-corpus");
        return Check(folder, id => catalog.Find(id) != null, Debug.Log, Debug.LogError);
    }

    /// <summary>El corpus de esa carpeta contra su expected.json; sin nada del editor.</summary>
    public static bool Check(string folder, Func<string, bool> knownPiece, Action<string> log, Action<string> error)
    {
        string expectedPath = Path.Combine(folder, "expected.json");
        if (!File.Exists(expectedPath))
        {
            error($"MatteCorpusCheck: no está {expectedPath}.");
            return false;
        }
        List<object> cases;
        try
        {
            var root = StrictJson.Parse(File.ReadAllText(expectedPath, Encoding.UTF8)) as Dictionary<string, object>;
            cases = root != null && root.TryGetValue("cases", out var list) ? list as List<object> : null;
        }
        catch (StrictJson.Error e)
        {
            error("MatteCorpusCheck: expected.json no se puede leer: " + e.Message);
            return false;
        }
        if (cases == null || cases.Count == 0)
        {
            error("MatteCorpusCheck: expected.json no tiene casos.");
            return false;
        }

        int passed = 0, pending = 0;
        var failures = new List<string>();
        foreach (var item in cases)
        {
            var entry = item as Dictionary<string, object>;
            string file = Text(entry, "file"), expect = Text(entry, "expect");
            if (file == null || expect == null)
            {
                failures.Add("un caso sin \"file\" o sin \"expect\"");
                continue;
            }
            if (entry.TryGetValue("pending", out var p) && p is bool isPending && isPending)
            {
                pending++;
                continue;
            }

            var accepted = new List<string> { expect };
            if (entry.TryGetValue("alsoAccepted", out var also) && also is List<object> others)
                foreach (var other in others)
                    if (other is string code) accepted.Add(code);

            string got, detail = "";
            var contents = default(MattePackage.Contents);
            try
            {
                contents = MattePackage.Load(Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar)), knownPiece);
                got = "ok";
            }
            catch (MattePackage.LoadError e)
            {
                got = Code(e.Problem);
                detail = e.Message;
            }
            catch (Exception e)
            {
                // Load solo debería lanzar LoadError: cualquier otra cosa es un fallo del cargador.
                got = "exception " + e.GetType().Name;
                detail = e.Message;
            }

            var problems = new List<string>();
            if (!accepted.Contains(got))
                problems.Add($"se esperaba {string.Join(" o ", accepted)} y da {got}" + (detail.Length > 0 ? $" ({detail})" : ""));
            else if (got == "ok" && entry.TryGetValue("facts", out var f) && f is Dictionary<string, object> facts)
                CheckFacts(contents, facts, problems);

            if (problems.Count == 0) passed++;
            else failures.Add(file + ": " + string.Join("; ", problems));
        }

        foreach (var failure in failures) error("MatteCorpusCheck: " + failure);
        string summary = $"MatteCorpusCheck: {passed} bien, {failures.Count} mal, {pending} pendientes (de {cases.Count}).";
        if (failures.Count == 0) log(summary);
        else error(summary);
        return failures.Count == 0;
    }

    // Lo que tiene que leerse de un archivo bueno. "sceneFormat" no se mira: el SceneDoc no guarda el formato del
    // archivo (al guardar usa el más antiguo que le sirve).
    static void CheckFacts(MattePackage.Contents contents, Dictionary<string, object> facts, List<string> problems)
    {
        var doc = contents.doc;
        int anims = 0;
        foreach (var piece in doc.pieces) anims += piece.anims.Count;
        foreach (var (name, value) in facts)
        {
            switch (name)
            {
                case "title":
                    if (contents.title != value as string) problems.Add($"título {Quote(contents.title)}, se esperaba {Quote(value as string)}");
                    break;
                case "environment":
                    if (doc.environment != value as string) problems.Add($"entorno {Quote(doc.environment)}, se esperaba {Quote(value as string)}");
                    break;
                case "pieces":
                    Number(name, doc.pieces.Count, value, problems);
                    break;
                case "anims":
                    Number(name, anims, value, problems);
                    break;
                case "cameraFov":
                    Number(name, doc.camera.fov, value, problems);
                    break;
            }
        }
    }

    static void Number(string name, double actual, object expected, List<string> problems)
    {
        if (expected is not double number || Math.Abs(actual - number) > 1e-4)
            problems.Add($"{name} {actual.ToString(CultureInfo.InvariantCulture)}, se esperaba {Convert.ToString(expected, CultureInfo.InvariantCulture)}");
    }

    static string Text(Dictionary<string, object> entry, string key) =>
        entry != null && entry.TryGetValue(key, out var value) ? value as string : null;

    static string Quote(string text) => text == null ? "null" : "\"" + text + "\"";

    /// <summary>El código del corpus para ese problema: el nombre en snake_case (TooBig → too_big).</summary>
    public static string Code(MattePackage.Problem problem)
    {
        string name = problem.ToString();
        var code = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i])) code.Append('_');
            code.Append(char.ToLowerInvariant(name[i]));
        }
        return code.ToString();
    }
}
