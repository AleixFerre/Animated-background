using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

// El panel de la derecha: la pieza elegida, con Duplicar / Borrar y sus animaciones del catálogo
// (PieceAnimations): añadir (como mucho 3), quitar y ajustar cada una con sus barras. Solo se ve con una pieza
// elegida. Se rehace entero al elegir otra pieza, al añadir o quitar una animación, al deshacer y al cambiar de
// idioma; mover una barra solo cambia su texto (rehacerlo cortaría el arrastre).
public sealed partial class SceneEditorController
{
    RectTransform _inspector;

    void BuildInspector()
    {
        _inspector = NewRect("Pieza elegida", _canvas);
        // Arriba a la derecha, bajo el botón "Menú" del menú del programa.
        _inspector.anchorMin = _inspector.anchorMax = _inspector.pivot = new Vector2(1f, 1f);
        _inspector.anchoredPosition = new Vector2(0f, -44f);
        _inspector.gameObject.AddComponent<Image>().color = PanelColor;
        _inspector.gameObject.SetActive(false);
    }

    void RebuildInspector()
    {
        if (_inspector == null) return;
        foreach (Transform child in _inspector) Destroy(child.gameObject);
        bool show = _selected >= 0 && _selected < _doc.pieces.Count;
        _inspector.gameObject.SetActive(show);
        if (!show) return;

        var data = _doc.pieces[_selected];
        float y = -Pad;
        var definition = catalog != null ? catalog.Find(data.piece) : null;
        var name = Label(Row(_inspector, ref y, 20f), definition != null ? PieceCatalog.DisplayName(definition) : data.piece,
            14, TextAnchor.MiddleLeft, Accent, strong: true);
        name.horizontalOverflow = HorizontalWrapMode.Overflow;

        var actions = Grid(_inspector, ref y, 2, 2, RowHeight);
        Button(actions, () => UiText.Get("editor.duplicate"), Duplicate, localized: false);
        Button(actions, () => UiText.Get("editor.delete"), Delete, localized: false);

        y -= 6f;
        PlainHeading(_inspector, ref y, UiText.Get("editor.animations"));
        if (data.anims.Count == 0)
            Label(Row(_inspector, ref y, 18f), UiText.Get("editor.no_animations"), 11, TextAnchor.MiddleLeft,
                new Color(TextColor.r, TextColor.g, TextColor.b, 0.6f));

        for (int a = 0; a < data.anims.Count; a++)
        {
            var anim = data.anims[a];
            var kind = anim.Kind;
            if (kind == null) continue;
            int animIndex = a;

            // Nombre y ×.
            var header = Row(_inspector, ref y, 20f);
            var title = Label(header, PieceAnimations.DisplayName(kind), 12, TextAnchor.MiddleLeft, TextColor, strong: true);
            title.rectTransform.offsetMax = new Vector2(-26f, 0f);
            var remove = NewRect("Quitar", header);
            remove.anchorMin = remove.anchorMax = remove.pivot = new Vector2(1f, 0.5f);
            remove.sizeDelta = new Vector2(22f, 20f);
            Button(remove, () => "×", () => RemoveAnim(animIndex), localized: false, size: 14);

            for (int p = 0; p < kind.parameters.Length; p++)
            {
                var param = kind.parameters[p];
                int paramIndex = p;
                var row = Row(_inspector, ref y, 18f);
                var labelBox = NewRect("Ajuste", row);
                labelBox.anchorMin = Vector2.zero;
                labelBox.anchorMax = new Vector2(0.48f, 1f);
                labelBox.offsetMin = labelBox.offsetMax = Vector2.zero;
                var label = Label(labelBox, "", 10, TextAnchor.MiddleLeft, TextColor);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 7;
                label.resizeTextMaxSize = 10;
                label.text = ParamText(param, anim.values[p]);
                var slider = Slider(row, param.min, param.max, value =>
                {
                    float set = SetAnimParam(animIndex, paramIndex, value);
                    label.text = ParamText(param, set);
                }, wholeNumbers: false, split: 0.5f);
                slider.SetValueWithoutNotify(anim.values[p]);
            }
            y -= 4f;
        }

        if (data.anims.Count < PieceAnimations.MaxPerPiece)
        {
            y -= 2f;
            PlainHeading(_inspector, ref y, UiText.Get("editor.add_animation"));
            var add = Grid(_inspector, ref y, PieceAnimations.All.Length, 3, 20f);
            foreach (var kind in PieceAnimations.All)
            {
                var captured = kind;
                Button(add, () => PieceAnimations.DisplayName(captured), () => AddAnim(captured), localized: false, size: 11);
            }
        }

        _inspector.sizeDelta = new Vector2(PanelWidth, -y + Pad - Gap);
    }

    // "Altura  0.5 m": el nombre del ajuste, el valor con sus decimales y la unidad.
    static string ParamText(PieceAnimations.Param param, float value) =>
        $"{PieceAnimations.ParamName(param)}  <b>{value.ToString("F" + param.decimals, CultureInfo.InvariantCulture)}{(param.unit.Length > 0 ? " " + param.unit : "")}</b>";

    // Un encabezado sin traducir otra vez (el panel se rehace al cambiar de idioma).
    void PlainHeading(RectTransform panel, ref float y, string text)
    {
        var label = Label(Row(panel, ref y, 16f), text.ToUpperInvariant(), 11, TextAnchor.MiddleLeft, Accent, strong: true);
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
    }

    // ---------- cambios en las animaciones ----------

    void AddAnim(PieceAnimations.Kind kind)
    {
        if (_selected < 0) return;
        var data = _doc.pieces[_selected];
        if (data.anims.Count >= PieceAnimations.MaxPerPiece) return;
        string before = _doc.ToJson();
        data.anims.Add(PieceAnimations.Create(kind));
        if (!Fits())
        {
            data.anims.RemoveAt(data.anims.Count - 1);
            return;
        }
        Remember(before);
        Changed();
        RebuildInspector();
    }

    void RemoveAnim(int index)
    {
        if (_selected < 0) return;
        var data = _doc.pieces[_selected];
        if (index < 0 || index >= data.anims.Count) return;
        Remember(_doc.ToJson());
        data.anims.RemoveAt(index);
        Changed();
        RebuildInspector();
    }

    // Mover una barra: el valor, redondeado y dentro de su rango; los cambios seguidos de la misma barra son un
    // solo paso de deshacer. Devuelve el valor que queda.
    float SetAnimParam(int animIndex, int paramIndex, float value)
    {
        if (_selected < 0) return value;
        var anim = _doc.pieces[_selected].anims[animIndex];
        var param = anim.Kind.parameters[paramIndex];
        float set = param.Clamp(value);
        if (Mathf.Approximately(set, anim.values[paramIndex])) return set;
        Edit($"anim-{animIndex}-{paramIndex}", () => anim.values[paramIndex] = set);
        return set;
    }
}
