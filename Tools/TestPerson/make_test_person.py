"""Genera Assets/Shared/Editor/TestPerson.png: un maniqui (cabeza, cuello y hombros) sombreado
sobre verde puro, como lo entrega NVIDIA Broadcast con el fondo verde. Sirve para probar el
recorte y la iluminacion en el Editor sin usar la webcam.
Uso: python make_test_person.py <salida.png>"""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

W, H, SS = 1920, 1080, 2
w, h = W * SS, H * SS
mask = Image.new("L", (w, h), 0)
d = ImageDraw.Draw(mask)
cx = w // 2
d.ellipse([cx - 190 * SS, 250 * SS, cx + 190 * SS, 730 * SS], fill=255)           # cabeza
d.rectangle([cx - 95 * SS, 640 * SS, cx + 95 * SS, 820 * SS], fill=255)             # cuello
d.rounded_rectangle([cx - 520 * SS, 780 * SS, cx + 520 * SS, h + 200 * SS], radius=260 * SS, fill=255)  # hombros
mask = mask.resize((W, H), Image.LANCZOS)

# sombreado: piel/tela con un poco de volumen (mas claro arriba a la izquierda)
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
shade = 0.75 + 0.25 * np.clip(1.0 - ((xx - W * 0.42) ** 2 + (yy - H * 0.35) ** 2) / (W * 0.45) ** 2, 0, 1)
skin = np.array([205, 160, 130], np.float32)
shirt = np.array([60, 70, 95], np.float32)
body = np.where((yy > 790)[..., None], shirt, skin) * shade[..., None]
green = np.array([0, 255, 0], np.float32)
a = (np.asarray(mask, np.float32) / 255.0)[..., None]
img = body * a + green * (1 - a)
Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)).save(sys.argv[1], optimize=True)
print(sys.argv[1])
