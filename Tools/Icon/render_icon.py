"""Render the Matte Studio app icon from MatteStudioIcon.svg.

Writes:
  Assets/Shared/Icons/MatteStudioIcon.png  1024 px, the Default Icon in Unity's Player Settings
  installer/MatteStudio.ico                16-256 px, the installer's SetupIconFile

The SVG is drawn by headless Microsoft Edge (or Chrome) at 1024 px with a transparent background,
then downscaled with Pillow. Run from anywhere: python Tools/Icon/render_icon.py
"""
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
SVG = Path(__file__).with_name("MatteStudioIcon.svg")
PNG_OUT = ROOT / "Assets" / "Shared" / "Icons" / "MatteStudioIcon.png"
ICO_OUT = ROOT / "installer" / "MatteStudio.ico"
RENDER = 1024
ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]

BROWSERS = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]


def find_browser():
    for path in BROWSERS:
        if os.path.exists(path):
            return path
    for name in ("msedge", "chrome", "google-chrome", "chromium"):
        found = shutil.which(name)
        if found:
            return found
    sys.exit("No Edge or Chrome found to draw the SVG.")


def render_svg(tmp):
    page = Path(tmp) / "icon.html"
    shot = Path(tmp) / "icon.png"
    page.write_text(
        "<!doctype html><html><body style='margin:0;background:transparent'>"
        f"<img src='{SVG.as_uri()}' width='{RENDER}' height='{RENDER}' style='display:block'>"
        "</body></html>",
        encoding="utf-8",
    )
    subprocess.run(
        [
            find_browser(), "--headless=new", "--disable-gpu", "--hide-scrollbars",
            "--default-background-color=00000000", f"--window-size={RENDER},{RENDER}",
            f"--user-data-dir={Path(tmp) / 'profile'}",
            f"--screenshot={shot}", page.as_uri(),
        ],
        check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120,
    )
    image = Image.open(shot).convert("RGBA")
    if image.size != (RENDER, RENDER):
        sys.exit(f"The browser drew {image.size}, expected {RENDER}x{RENDER}.")
    return image


def main():
    with tempfile.TemporaryDirectory() as tmp:
        big = render_svg(tmp)
    PNG_OUT.parent.mkdir(parents=True, exist_ok=True)
    big.save(PNG_OUT, optimize=True)
    frames = [big.resize((s, s), Image.LANCZOS) for s in ICO_SIZES]
    frames[-1].save(ICO_OUT, format="ICO", sizes=[(s, s) for s in ICO_SIZES], append_images=frames[:-1])
    print(f"Wrote {PNG_OUT.relative_to(ROOT)} and {ICO_OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
