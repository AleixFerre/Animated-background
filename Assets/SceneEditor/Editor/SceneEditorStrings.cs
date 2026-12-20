using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;

// The scene editor's texts in the "UI" string table (en, es, pt-BR, zh-Hans). Ensure() adds the keys
// that are missing and leaves existing ones alone, so translations fixed by hand in the Localization
// Tables window are kept. Called by Build Scene Editor Scene.
public static class SceneEditorStrings
{
    // key, English, Spanish, Portuguese (Brazil), Chinese (Simplified)
    static readonly string[][] Texts =
    {
        new[] { "menu.scene_editor", "Scene editor", "Editor de escenas", "Editor de cenas", "场景编辑器" },
        new[] { "editor.pieces", "Pieces", "Piezas", "Peças", "部件" },
        new[] { "editor.capacity", "Capacity {0} %", "Capacidad {0} %", "Capacidade {0} %", "容量 {0}%" },
        new[] { "editor.undo", "Undo", "Deshacer", "Desfazer", "撤销" },
        new[] { "editor.redo", "Redo", "Rehacer", "Refazer", "重做" },
        new[] { "editor.duplicate", "Duplicate", "Duplicar", "Duplicar", "复制" },
        new[] { "editor.delete", "Delete", "Borrar", "Excluir", "删除" },
        new[] { "editor.save", "Save", "Guardar", "Salvar", "保存" },
        new[] { "editor.exit", "Exit", "Salir", "Sair", "退出" },
        new[] { "editor.saved", "Draft saved", "Borrador guardado", "Rascunho salvo", "草稿已保存" },
        new[] { "editor.full", "The scene is full", "La escena está llena", "A cena está cheia", "场景已满" },
        new[]
        {
            "editor.load_failed", "Couldn't read the draft: starting a new one", "No se pudo leer el borrador: empiezas uno nuevo",
            "Não foi possível ler o rascunho: começando um novo", "无法读取草稿，已新建一个",
        },
        new[]
        {
            "editor.help",
            "<b>Click</b> select   <b>Drag</b> move\n<b>Wheel</b> nearer / farther\n<b>Shift + wheel</b> size   <b>Q E</b> turn\n<b>Del</b> delete   <b>Ctrl+D</b> duplicate\n<b>Ctrl+Z / Y</b> undo / redo",
            "<b>Clic</b> elegir   <b>Arrastrar</b> mover\n<b>Rueda</b> acercar / alejar\n<b>Mayús + rueda</b> tamaño   <b>Q E</b> girar\n<b>Supr</b> borrar   <b>Ctrl+D</b> duplicar\n<b>Ctrl+Z / Y</b> deshacer / rehacer",
            "<b>Clique</b> escolher   <b>Arrastar</b> mover\n<b>Roda</b> aproximar / afastar\n<b>Shift + roda</b> tamanho   <b>Q E</b> girar\n<b>Del</b> excluir   <b>Ctrl+D</b> duplicar\n<b>Ctrl+Z / Y</b> desfazer / refazer",
            "<b>单击</b> 选择   <b>拖动</b> 移动\n<b>滚轮</b> 拉近 / 推远\n<b>Shift + 滚轮</b> 大小   <b>Q E</b> 旋转\n<b>Del</b> 删除   <b>Ctrl+D</b> 复制\n<b>Ctrl+Z / Y</b> 撤销 / 重做",
        },
        new[] { "piece.islands/large", "Large island", "Isla grande", "Ilha grande", "大岛" },
        new[] { "piece.islands/medium", "Medium island", "Isla mediana", "Ilha média", "中岛" },
        new[] { "piece.islands/small", "Small island", "Isla pequeña", "Ilha pequena", "小岛" },
        new[] { "piece.trees/pine-1", "Pine 1", "Pino 1", "Pinheiro 1", "松树 1" },
        new[] { "piece.trees/pine-2", "Pine 2", "Pino 2", "Pinheiro 2", "松树 2" },
        new[] { "piece.trees/pine-3", "Pine 3", "Pino 3", "Pinheiro 3", "松树 3" },
        new[] { "piece.trees/bush-round", "Round bush", "Arbusto redondo", "Arbusto redondo", "圆灌木" },
        new[] { "piece.trees/bush-flowers", "Flowering bush", "Arbusto con flores", "Arbusto florido", "开花灌木" },
        new[] { "piece.sky/cloud-long", "Long cloud", "Nube alargada", "Nuvem alongada", "长云" },
        new[] { "piece.sky/cloud-puffy", "Puffy cloud", "Nube esponjosa", "Nuvem fofa", "蓬松的云" },
        new[] { "piece.sky/sun", "Sun", "Sol", "Sol", "太阳" },
    };

    static readonly string[] Languages = { "en", "es", "pt-BR", "zh-Hans" };

    public static void Ensure()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(UiText.Table)
                         ?? throw new System.Exception($"String table '{UiText.Table}' not found.");
        var shared = collection.SharedData;
        foreach (var row in Texts)
        {
            if (shared.GetEntry(row[0]) == null) shared.AddKey(row[0]);
            for (int i = 0; i < Languages.Length; i++)
            {
                var table = collection.GetTable(Languages[i]) as UnityEngine.Localization.Tables.StringTable;
                if (table == null || !string.IsNullOrEmpty(table.GetEntry(row[0])?.Value)) continue;
                table.AddEntry(row[0], row[i + 1]);
                EditorUtility.SetDirty(table);
            }
        }
        EditorUtility.SetDirty(shared);
        AssetDatabase.SaveAssets();
        Debug.Log("SceneEditorStrings: texts in the UI table are up to date.");
    }
}
