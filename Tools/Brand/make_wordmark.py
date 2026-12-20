"""Genera Assets/Shared/Resources/MatteStudioWordmark.svg: el nombre de la app en Stardom, como contornos.

Solo guarda los contornos de las letras (ningún dato de la fuente): la licencia de Stardom (Indian Type
Foundry, fontshare.com) no permite ponerla en el repositorio, así que pasa la ruta de tu copia.
El viewBox es la tinta del texto más 4 unidades de la fuente por cada lado; ancho y alto, en décimas.
Si el nombre cambia de alto (letras con o sin descendente), ajusta WordmarkInkHeight en ControlMenu.cs.

Uso: python Tools/Brand/make_wordmark.py <Stardom-Regular.otf> [nombre] [salida.svg]
"""
import sys
from pathlib import Path

from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parents[2]
font = TTFont(sys.argv[1])
text = sys.argv[2] if len(sys.argv) > 2 else "Matte Studio"
out = Path(sys.argv[3]) if len(sys.argv) > 3 else ROOT / "Assets" / "Shared" / "Resources" / "MatteStudioWordmark.svg"
MINT = "#8FF0C8"

glyphs, cmap, hmtx = font.getGlyphSet(), font.getBestCmap(), font["hmtx"]


def kerning(left, right):
    """Ajuste de pares del GPOS (formatos 1 y 2), si la fuente tiene alguno para este par."""
    if "GPOS" not in font:
        return 0
    for lookup in font["GPOS"].table.LookupList.Lookup:
        if lookup.LookupType not in (2, 9):
            continue
        for sub in lookup.SubTable:
            if lookup.LookupType == 9:
                if sub.ExtensionLookupType != 2:
                    continue
                sub = sub.ExtSubTable
            covered = sub.Coverage.glyphs
            if left not in covered:
                continue
            if sub.Format == 1:
                for pair in sub.PairSet[covered.index(left)].PairValueRecord:
                    if pair.SecondGlyph == right and pair.Value1 is not None:
                        return getattr(pair.Value1, "XAdvance", 0) or 0
            elif sub.Format == 2:
                value = sub.Class1Record[sub.ClassDef1.classDefs.get(left, 0)] \
                    .Class2Record[sub.ClassDef2.classDefs.get(right, 0)].Value1
                if value is not None and getattr(value, "XAdvance", 0):
                    return value.XAdvance
    return 0


names = [cmap[ord(c)] for c in text]
path = SVGPathPen(glyphs, ntos=lambda v: "%d" % round(v))
bounds = BoundsPen(glyphs)
x = 0
for i, name in enumerate(names):
    flip = (1, 0, 0, -1, x, 0)  # y hacia abajo, como en SVG
    glyphs[name].draw(TransformPen(path, flip))
    glyphs[name].draw(TransformPen(bounds, flip))
    x += hmtx[name][0] + (kerning(name, names[i + 1]) if i + 1 < len(names) else 0)

xmin, ymin, xmax, ymax = bounds.bounds
vx, vy = int(round(xmin)) - 4, int(round(ymin)) - 4
vw, vh = int(round(xmax - xmin)) + 8, int(round(ymax - ymin)) + 8
svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{vx} {vy} {vw} {vh}" '
       f'width="{round(vw / 10)}" height="{round(vh / 10)}"><path fill="{MINT}" d="{path.getCommands()}"/></svg>')
out.write_text(svg, encoding="utf-8", newline="")
print(out, f"tinta {vw}x{vh} unidades")
