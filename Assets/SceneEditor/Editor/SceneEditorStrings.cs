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
        new[] { "editor.full", "The scene is full", "La escena está llena", "A cena está cheia", "场景已满" },
        new[] { "editor.scene_saved", "Scene saved", "Escena guardada", "Cena salva", "场景已保存" },
        new[]
        {
            "editor.scene_load_failed", "Couldn't read the scene: it starts empty", "No se pudo leer la escena: empieza vacía",
            "Não foi possível ler a cena: ela começa vazia", "无法读取场景，已从空白开始",
        },
        new[] { "editor.scene", "Scene", "Escena", "Cena", "场景" },
        new[] { "editor.name_hint", "Scene name", "Nombre de la escena", "Nome da cena", "场景名称" },
        new[] { "editor.new", "New", "Nueva", "Nova", "新建" },
        new[] { "editor.copy", "Copy", "Copiar", "Copiar", "复制" },
        new[] { "editor.copy_suffix", "(copy)", "(copia)", "(cópia)", "（副本）" },
        new[] { "editor.copied", "Copy created: you're editing it", "Copia creada: estás editándola", "Cópia criada: você está editando ela", "已创建副本，正在编辑副本" },
        new[] { "editor.confirm", "Sure?", "¿Seguro?", "Certeza?", "确定？" },
        new[] { "editor.deleted", "Scene deleted", "Escena borrada", "Cena excluída", "场景已删除" },
        new[] { "editor.animate", "Animate", "Animar", "Animar", "动画" },
        new[] { "editor.animations", "Animations", "Animaciones", "Animações", "动画" },
        new[] { "editor.add_animation", "Add animation", "Añadir animación", "Adicionar animação", "添加动画" },
        new[] { "editor.no_animations", "None yet: add one below", "Ninguna: añade una abajo", "Nenhuma: adicione uma abaixo", "暂无动画，可在下方添加" },
        new[] { "menu.my_scenes", "My scenes", "Mis escenas", "Minhas cenas", "我的场景" },
        new[] { "menu.new_scene", "New scene", "Nueva escena", "Nova cena", "新建场景" },
        new[] { "menu.edit_scene", "Edit", "Editar", "Editar", "编辑" },
        new[] { "anim.anim/float", "Float", "Flotar", "Flutuar", "漂浮" },
        new[] { "anim.anim/sway", "Sway", "Balancear", "Balançar", "摇摆" },
        new[] { "anim.anim/spin", "Spin", "Girar", "Girar", "旋转" },
        new[] { "anim.anim/pulse", "Pulse", "Latir", "Pulsar", "脉动" },
        new[] { "anim.anim/drift", "Drift", "Desplazar", "Deslizar", "漂移" },
        new[] { "anim.param.height", "Height", "Altura", "Altura", "高度" },
        new[] { "anim.param.period", "Period", "Periodo", "Período", "周期" },
        new[] { "anim.param.phase", "Offset", "Desfase", "Defasagem", "相位" },
        new[] { "anim.param.angle", "Angle", "Ángulo", "Ângulo", "角度" },
        new[] { "anim.param.speed", "Speed", "Velocidad", "Velocidade", "速度" },
        new[] { "anim.param.amount", "Amount", "Cantidad", "Intensidade", "幅度" },
        new[] { "anim.param.x", "X", "X", "X", "X" },
        new[] { "anim.param.y", "Y", "Y", "Y", "Y" },
        new[] { "anim.param.z", "Z", "Z", "Z", "Z" },
        new[] { "editor.move", "Move", "Mover", "Mover", "移动" },
        new[] { "editor.rotate", "Rotate", "Girar", "Girar", "旋转" },
        new[] { "editor.scale", "Scale", "Escalar", "Escala", "缩放" },
        new[] { "editor.camera", "Camera", "Cámara", "Câmera", "相机" },
        new[] { "editor.fov", "FOV {0}°", "Campo {0}°", "Campo {0}°", "视角 {0}°" },
        new[] { "editor.reset_view", "Reset view", "Reencuadrar", "Reenquadrar", "重置视角" },
        new[] { "editor.person", "Person", "Persona", "Pessoa", "人物" },
        new[]
        {
            "editor.controls",
            "<b>PIECES</b>\n<b>Click</b> select   <b>Drag</b> move   <b>Esc</b> none\n<b>W E R</b> move / rotate / scale handles\n<b>Wheel</b> nearer / farther   <b>Shift + wheel</b> size\n<b>Del</b> delete   <b>Ctrl+D</b> duplicate\n<b>CAMERA</b>  (saved with the scene)\n<b>Right button</b> look  + <b>W A S D Q E</b> fly\n<b>Middle button</b> pan   <b>Wheel</b> (nothing selected) forward\n<b>P</b> show / hide the person\n<b>Ctrl+Z / Y</b> undo / redo   <b>Ctrl+S</b> save",
            "<b>PIEZAS</b>\n<b>Clic</b> elegir   <b>Arrastrar</b> mover   <b>Esc</b> ninguna\n<b>W E R</b> controles de mover / girar / escalar\n<b>Rueda</b> acercar / alejar   <b>Mayús + rueda</b> tamaño\n<b>Supr</b> borrar   <b>Ctrl+D</b> duplicar\n<b>CÁMARA</b>  (se guarda con la escena)\n<b>Botón derecho</b> mirar  + <b>W A S D Q E</b> volar\n<b>Botón central</b> desplazar   <b>Rueda</b> (sin pieza) avanzar\n<b>P</b> mostrar / ocultar la persona\n<b>Ctrl+Z / Y</b> deshacer / rehacer   <b>Ctrl+S</b> guardar",
            "<b>PEÇAS</b>\n<b>Clique</b> escolher   <b>Arrastar</b> mover   <b>Esc</b> nenhuma\n<b>W E R</b> controles de mover / girar / escala\n<b>Roda</b> aproximar / afastar   <b>Shift + roda</b> tamanho\n<b>Del</b> excluir   <b>Ctrl+D</b> duplicar\n<b>CÂMERA</b>  (salva com a cena)\n<b>Botão direito</b> olhar  + <b>W A S D Q E</b> voar\n<b>Botão do meio</b> deslocar   <b>Roda</b> (sem peça) avançar\n<b>P</b> mostrar / ocultar a pessoa\n<b>Ctrl+Z / Y</b> desfazer / refazer   <b>Ctrl+S</b> salvar",
            "<b>部件</b>\n<b>单击</b> 选择   <b>拖动</b> 移动   <b>Esc</b> 取消选择\n<b>W E R</b> 移动 / 旋转 / 缩放控件\n<b>滚轮</b> 拉近 / 推远   <b>Shift + 滚轮</b> 大小\n<b>Del</b> 删除   <b>Ctrl+D</b> 复制\n<b>相机</b>（随场景保存）\n<b>右键</b> 环顾  + <b>W A S D Q E</b> 飞行\n<b>中键</b> 平移   <b>滚轮</b>（未选部件）前进\n<b>P</b> 显示 / 隐藏人物\n<b>Ctrl+Z / Y</b> 撤销 / 重做   <b>Ctrl+S</b> 保存",
        },
        new[] { "editor.import", "Import", "Importar", "Importar", "导入" },
        new[] { "editor.export", "Export", "Exportar", "Exportar", "导出" },
        new[] { "editor.default_name", "My scene", "Mi escena", "Minha cena", "我的场景" },
        new[] { "matte.file_type", "Matte Studio scene", "Escena de Matte Studio", "Cena do Matte Studio", "Matte Studio 场景" },
        new[] { "matte.exported", "Saved {0}", "Guardado {0}", "Salvo {0}", "已保存 {0}" },
        new[] { "matte.imported_as", "Imported as “{0}”", "Importada como «{0}»", "Importada como “{0}”", "已导入为“{0}”" },
        new[] { "matte.invalid", "That file isn't a valid scene", "Ese archivo no es una escena válida", "Esse arquivo não é uma cena válida", "该文件不是有效的场景" },
        new[] { "matte.too_big", "That file is too big", "Ese archivo es demasiado grande", "Esse arquivo é grande demais", "该文件太大" },
        new[]
        {
            "matte.newer", "That scene needs a newer Matte Studio", "Esa escena necesita un Matte Studio más nuevo",
            "Essa cena precisa de um Matte Studio mais novo", "该场景需要更新版本的 Matte Studio",
        },
        new[] { "matte.write_failed", "Couldn't save the file", "No se pudo guardar el archivo", "Não foi possível salvar o arquivo", "无法保存文件" },
        new[] { "matte.read_failed", "Couldn't read the file", "No se pudo leer el archivo", "Não foi possível ler o arquivo", "无法读取文件" },
        new[] { "matte.no_dialog", "No file picker on this system", "No hay selector de archivos en este sistema", "Não há seletor de arquivos neste sistema", "此系统没有文件选择器" },
        new[] { "category.islands", "Islands", "Islas", "Ilhas", "岛屿" },
        new[] { "category.trees", "Trees", "Árboles", "Árvores", "树木" },
        new[] { "category.plants", "Plants", "Plantas", "Plantas", "植物" },
        new[] { "category.rocks", "Rocks", "Rocas", "Rochas", "岩石" },
        new[] { "category.sky", "Sky", "Cielo", "Céu", "天空" },
        new[] { "category.city", "City", "Ciudad", "Cidade", "城市" },
        new[] { "category.sea", "Sea", "Mar", "Mar", "海洋" },
        new[] { "category.home", "Home", "Casa", "Casa", "家居" },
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
        new[] { "piece.sky/moon", "Moon", "Luna", "Lua", "月亮" },
        new[] { "piece.trees/fir-a", "Fir 1", "Abeto 1", "Abeto 1", "冷杉 1" },
        new[] { "piece.trees/fir-b", "Fir 2", "Abeto 2", "Abeto 2", "冷杉 2" },
        new[] { "piece.trees/fir-c", "Fir 3", "Abeto 3", "Abeto 3", "冷杉 3" },
        new[] { "piece.trees/dead", "Bare tree", "Árbol seco", "Árvore seca", "枯树" },
        new[] { "piece.plants/fern", "Fern", "Helecho", "Samambaia", "蕨类" },
        new[] { "piece.plants/mushrooms", "Mushrooms", "Setas", "Cogumelos", "蘑菇" },
        new[] { "piece.plants/stump", "Stump", "Tocón", "Toco", "树桩" },
        new[] { "piece.plants/log", "Log", "Tronco", "Tronco", "原木" },
        new[] { "piece.rocks/mossy", "Mossy rocks", "Rocas con musgo", "Rochas com musgo", "苔藓岩石" },
        new[] { "piece.rocks/boulder", "Boulder", "Roca grande", "Pedregulho", "巨石" },
        new[] { "piece.rocks/rock", "Rock", "Roca", "Rocha", "石头" },
        new[] { "piece.city/tower-pointed", "Pointed tower", "Torre puntiaguda", "Torre pontiaguda", "尖顶塔楼" },
        new[] { "piece.city/tower-spire", "Spire tower", "Torre con aguja", "Torre com agulha", "尖塔" },
        new[] { "piece.city/tower-round", "Round tower", "Torre redonda", "Torre redonda", "圆塔" },
        new[] { "piece.city/tower-block", "Block tower", "Torre cuadrada", "Torre quadrada", "方塔" },
        new[] { "piece.city/hover-car", "Flying car", "Coche volador", "Carro voador", "飞行汽车" },
        new[] { "piece.city/neon-24h", "24H neon sign", "Neón 24H", "Neon 24H", "24H 霓虹灯" },
        new[] { "piece.sea/tube-coral", "Tube coral", "Coral de tubo", "Coral tubular", "管珊瑚" },
        new[] { "piece.sea/branch-coral", "Branch coral", "Coral ramificado", "Coral ramificado", "枝状珊瑚" },
        new[] { "piece.sea/anemone", "Anemone", "Anémona", "Anêmona", "海葵" },
        new[] { "piece.sea/seaweed", "Seaweed", "Algas", "Algas", "海草" },
        new[] { "piece.sea/starfish", "Starfish", "Estrella de mar", "Estrela-do-mar", "海星" },
        new[] { "piece.sea/kelp", "Kelp", "Kelp", "Kelp", "海带" },
        new[] { "piece.sea/jellyfish", "Jellyfish", "Medusa", "Água-viva", "水母" },
        new[] { "piece.home/plant", "Potted plant", "Planta en maceta", "Planta em vaso", "盆栽" },
        new[] { "piece.home/books", "Books", "Libros", "Livros", "书" },
        new[] { "piece.home/teacup", "Mug", "Taza", "Caneca", "杯子" },
        new[] { "piece.home/lamp", "Floor lamp", "Lámpara de pie", "Luminária de chão", "落地灯" },
    };

    // Keys no longer used: removed from the table so it doesn't fill up with old texts.
    static readonly string[] Obsolete = { "editor.help", "editor.reset_camera", "editor.saved", "editor.load_failed", "matte.imported" };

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
        foreach (var key in Obsolete)
        {
            if (shared.GetEntry(key) == null) continue;
            foreach (var language in Languages)
                if (collection.GetTable(language) is UnityEngine.Localization.Tables.StringTable table && table.RemoveEntry(key))
                    EditorUtility.SetDirty(table);
            shared.RemoveKey(key);
        }
        EditorUtility.SetDirty(shared);
        AssetDatabase.SaveAssets();
        Debug.Log("SceneEditorStrings: texts in the UI table are up to date.");
    }
}
