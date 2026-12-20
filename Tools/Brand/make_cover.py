"""Genera la portada de itch.io (630x500): las seis escenas en mosaico, oscurecidas, con el nombre en
Stardom y el lema en Inter. No va en el repositorio de imágenes: se sube a mano en la página de itch.io.

Uso: python Tools/Brand/make_cover.py <Stardom-Regular.otf> <salida.png> [nombre]
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2]
stardom, out = sys.argv[1], Path(sys.argv[2])
name = sys.argv[3] if len(sys.argv) > 3 else "Matte Studio"
MINT, WHITE = (0x8F, 0xF0, 0xC8), (240, 242, 245)
W, H, SS = 630, 500, 4
SCENES = ["aurora-lake", "firefly-forest", "neon-city", "floating-islands", "underwater", "cozy-room"]

cover = Image.new("RGB", (W, H))
cw, ch = W // 2, (H + 2) // 3
for i, scene in enumerate(SCENES):
    shot = Image.open(ROOT / "docs" / "images" / f"{scene}.jpg").convert("RGB")
    # recorte centrado con el aspecto de la celda
    sw, sh = shot.size
    tw = round(sh * cw / ch)
    shot = shot.crop(((sw - tw) // 2, 0, (sw - tw) // 2 + tw, sh)).resize((cw, ch), Image.LANCZOS)
    cover.paste(shot, ((i % 2) * cw, (i // 2) * ch))

# Oscurece todo, y más la franja central donde va el texto.
cover = cover.point(lambda v: round(v * 0.55))
band = Image.new("L", (W, H), 0)
ImageDraw.Draw(band).rectangle((0, H * 0.30, W, H * 0.66), fill=190)
band = band.filter(ImageFilter.GaussianBlur(40))
cover = Image.composite(Image.new("RGB", (W, H), (12, 16, 28)), cover, band)

scale = 0.074  # px por unidad de la fuente
title = ImageFont.truetype(stardom, round(1000 * scale * SS))
inter = ImageFont.truetype(str(ROOT / "Assets" / "Shared" / "Resources" / "Fonts" / "Inter-SemiBold.otf"), 30 * SS)
layer = Image.new("RGBA", (W * SS, H * SS), (0, 0, 0, 0))
d = ImageDraw.Draw(layer)
baseline = 250
box = d.textbbox((0, 0), name, font=title, anchor="ls")
d.text((W * SS / 2 - (box[0] + box[2]) / 2, baseline * SS), name, font=title, fill=MINT + (255,), anchor="ls")
d.text((W * SS / 2, (baseline + 26) * SS), "Step into the scene", font=inter, fill=WHITE + (255,), anchor="mt")
layer = layer.resize((W, H), Image.LANCZOS)

img = cover.convert("RGBA")
img.alpha_composite(layer)
img.convert("RGB").save(out, optimize=True)
print(out, img.size)
