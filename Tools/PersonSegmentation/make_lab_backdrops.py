"""Makes the busy room backgrounds of the CutoutLab scenes (Assets/CutoutLab/Backdrops/*.jpg): flat 1280x720
views, as a webcam would see them, cut out of indoor 360-degree photos from Poly Haven (CC0). Behind the test
person they make the cut-out harder than a plain wall: chairs, shelves, windows, lamps.

Usage (Python with numpy and pillow):
  python make_lab_backdrops.py <panoramas folder> <output folder>            the views in VIEWS
  python make_lab_backdrops.py <panoramas folder> <output folder> --preview  8 views per room in one picture,
                                                                              to choose the angles
<panoramas folder> holds the tonemapped JPGs, e.g.
  https://dl.polyhaven.org/file/ph-assets/HDRIs/extra/Tonemapped%20JPG/poly_haven_studio.jpg
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw

Image.MAX_IMAGE_PIXELS = None
SRC, OUT = sys.argv[1], sys.argv[2]
PREVIEW = "--preview" in sys.argv
W, H = 1280, 720

# Output name -> (Poly Haven asset, yaw in degrees, pitch in degrees, horizontal field of view in degrees).
# A webcam on a desk: about 70 degrees across, looking level or a little down.
VIEWS = {
    "Office": ("poly_haven_studio", 205, -6, 70),        # two desks, monitors, chairs, window with trees
    "OfficeDesk": ("poly_haven_studio", 100, -6, 70),    # desk with microphone, office chair, window
    "Bedroom": ("lythwood_room", 200, -6, 70),           # bed, lamps, pictures, door
    "LivingRoom": ("reading_room", 35, -6, 70),          # armchair, sofa, plant, shelf, window
}
ROOMS = {"poly_haven_studio", "hotel_room", "lythwood_room", "reading_room"}  # for --preview


def view(pano, yaw, pitch, fov, width, height):
    """A pinhole view of an equirectangular panorama (bilinear)."""
    f = 0.5 * width / np.tan(np.radians(fov) / 2)
    x = np.arange(width) - (width - 1) / 2
    y = np.arange(height) - (height - 1) / 2
    xx, yy = np.meshgrid(x, y)
    d = np.stack([xx, -yy, np.full_like(xx, f)], -1)  # camera space: x right, y up, z forward
    d /= np.linalg.norm(d, axis=-1, keepdims=True)
    p, t = np.radians(pitch), np.radians(yaw)
    rx = np.array([[1, 0, 0], [0, np.cos(p), -np.sin(p)], [0, np.sin(p), np.cos(p)]])
    ry = np.array([[np.cos(t), 0, np.sin(t)], [0, 1, 0], [-np.sin(t), 0, np.cos(t)]])
    d = d @ (ry @ rx).T
    lon = np.arctan2(d[..., 0], d[..., 2])           # 0 = the panorama's centre
    lat = np.arcsin(np.clip(d[..., 1], -1, 1))
    ph, pw = pano.shape[:2]
    u = (lon / (2 * np.pi) + 0.5) * pw - 0.5
    v = (0.5 - lat / np.pi) * ph - 0.5
    u0 = np.floor(u).astype(int); v0 = np.clip(np.floor(v).astype(int), 0, ph - 2)
    fu = (u - u0)[..., None]; fv = np.clip(v - v0, 0, 1)[..., None]
    u0 %= pw; u1 = (u0 + 1) % pw
    a, b = pano[v0, u0], pano[v0, u1]
    c, e = pano[v0 + 1, u0], pano[v0 + 1, u1]
    out = (a * (1 - fu) + b * fu) * (1 - fv) + (c * (1 - fu) + e * fu) * fv
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))


def load(asset):
    return np.asarray(Image.open(os.path.join(SRC, asset + ".jpg")).convert("RGB"), dtype=np.float32)


os.makedirs(OUT, exist_ok=True)
if PREVIEW:
    tw, th = 320, 180
    for asset in sorted(ROOMS):
        pano = load(asset)
        sheet = Image.new("RGB", (tw * 4, th * 2))
        for k, yaw in enumerate(range(0, 360, 45)):
            tile = view(pano, yaw, -4, 70, tw, th)
            ImageDraw.Draw(tile).text((6, 4), f"{asset} yaw {yaw}", fill=(255, 255, 0))
            sheet.paste(tile, ((k % 4) * tw, (k // 4) * th))
        sheet.save(os.path.join(OUT, f"preview_{asset}.png"))
        print("preview", asset)
else:
    cache = {}
    for name, (asset, yaw, pitch, fov) in VIEWS.items():
        pano = cache.setdefault(asset, load(asset))
        view(pano, yaw, pitch, fov, W, H).save(os.path.join(OUT, name + ".jpg"), quality=92)
        print(name, asset, yaw, pitch, fov)
