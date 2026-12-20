"""Genera idle.png, la pantalla de espera de la camara virtual (islas desenfocadas, camara
tachada, "Matte Studio Camera" y "Waiting for Matte Studio..."). Uso: python make_idle.py <captura de la escena 16:9> <salida.png>"""
import sys
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter, ImageFont

W, H, SS = 1920, 1080, 4  # el icono se dibuja a 4x y se reduce, para suavizar bordes
FONTS = "C:/Windows/Fonts/"
import os
INTER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../../Assets/Shared/Resources/Fonts/")

src, out = sys.argv[1], sys.argv[2]
bg = Image.open(src).convert("RGB").resize((W, H), Image.LANCZOS)
bg = bg.filter(ImageFilter.GaussianBlur(30))
bg = ImageEnhance.Color(bg).enhance(1.15)
bg = ImageEnhance.Brightness(bg).enhance(0.58)
tint = Image.new("RGB", (W, H), (20, 22, 48))
bg = Image.blend(bg, tint, 0.18)
# viñeta suave
vignette = Image.radial_gradient("L").resize((W, H)).point(lambda v: int(255 - v * 0.55))
bg = ImageChops.multiply(bg, Image.merge("RGB", [vignette] * 3))

# icono: camara de video (Segoe Fluent Icons U+E714) con una barra diagonal y un hueco alrededor
size = 150 * SS
icon_font = ImageFont.truetype(FONTS + "SegoeIcons.ttf", size)
mask = Image.new("L", (size * 2, size * 2), 0)
d = ImageDraw.Draw(mask)
box = d.textbbox((0, 0), "\ue714", font=icon_font)
gw, gh = box[2] - box[0], box[3] - box[1]
ox, oy = (mask.width - gw) // 2 - box[0], (mask.height - gh) // 2 - box[1]
d.text((ox, oy), "\ue714", font=icon_font, fill=255)
# la barra se centra en los pixeles reales del glifo (textbbox no coincide con la tinta)
ink = mask.getbbox()
cx, cy = (ink[0] + ink[2]) / 2, (ink[1] + ink[3]) / 2
hx, hy = (ink[2] - ink[0]) / 2 + 12 * SS, (ink[3] - ink[1]) / 2 + 22 * SS  # sobresale lo mismo arriba y abajo
a, b = (cx - hx, cy - hy), (cx + hx, cy + hy)
d.line([a, b], fill=0, width=int(13 * SS * 2.2))  # hueco
d.line([a, b], fill=255, width=int(13 * SS * 0.8))  # barra
mask = mask.resize((mask.width // SS, mask.height // SS), Image.LANCZOS)

layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
icon = Image.new("RGBA", mask.size, (236, 234, 246, 255))
icon.putalpha(mask.point(lambda v: v * 0.92))
layer.alpha_composite(icon, ((W - mask.width) // 2, int(H * 0.40) - mask.height // 2))

d = ImageDraw.Draw(layer)
# Textos con Inter (OFL, la fuente de la app); titulo en el menta de la marca.
title = ImageFont.truetype(INTER + "Inter-SemiBold.otf", 84)
sub = ImageFont.truetype(INTER + "Inter-Regular.otf", 36)
d.text((W / 2, H * 0.585), "Matte Studio Camera", font=title, fill=(0x8F, 0xF0, 0xC8, 255), anchor="mm")
d.text((W / 2, H * 0.665), "Waiting for Matte Studio\u2026", font=sub, fill=(214, 220, 226, 255), anchor="mm")

img = bg.convert("RGBA")
img.alpha_composite(layer)
img.convert("RGB").save(out, optimize=True)
print(out, img.size)
