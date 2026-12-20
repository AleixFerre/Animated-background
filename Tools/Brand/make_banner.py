"""Genera docs/images/banner.jpg (960x250): la captura de Aurora Lake recortada y oscurecida, el nombre
en Stardom (menta de la marca) y el lema en Inter.

Uso: python Tools/Brand/make_banner.py <Stardom-Regular.otf> [nombre] [salida]
Stardom (Indian Type Foundry, fontshare.com) no puede ir en el repositorio: pasa la ruta de tu copia.
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
stardom = sys.argv[1]
name = sys.argv[2] if len(sys.argv) > 2 else "Matte Studio"
out = Path(sys.argv[3]) if len(sys.argv) > 3 else ROOT / "docs" / "images" / "banner.jpg"
TAGLINE = "Step into the scene"
MINT, WHITE = (0x8F, 0xF0, 0xC8), (240, 242, 245)
W, H, SS = 960, 250, 4

# Fondo: filas 138-388 de la captura de 960x540, a la mitad de brillo.
bg = Image.open(ROOT / "docs" / "images" / "aurora-lake.jpg").convert("RGB").crop((0, 138, W, 138 + H))
bg = bg.point(lambda v: round(v * 0.51 + 9))

# Texto a 4x y reducido. 0.0739 px por unidad de la fuente: la tinta de las mayúsculas empieza en y=60.
scale = 0.0739
title = ImageFont.truetype(stardom, round(1000 * scale * SS))
inter = ImageFont.truetype(str(ROOT / "Assets" / "Shared" / "Resources" / "Fonts" / "Inter-Regular.otf"), 26 * SS)
baseline = 60 + 740 * scale
layer = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
d = ImageDraw.Draw(layer)
box = d.textbbox((0, 0), name, font=title, anchor="ls")  # centra la tinta, no el avance
d.text((W * SS / 2 - (box[0] + box[2]) / 2, baseline * SS), name, font=title, fill=MINT + (255,), anchor="ls")
d.text((W * SS / 2, 171 * SS), TAGLINE, font=inter, fill=WHITE + (255,), anchor="mt")
layer = layer.resize((W, H), Image.LANCZOS)

img = bg.convert("RGBA")
img.alpha_composite(layer)
img.convert("RGB").save(out, quality=92, optimize=True)
print(out, img.size)
