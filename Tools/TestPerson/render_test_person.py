"""Renders Assets/Shared/Resources/TestPerson.png from Tools/TestPerson/TestPerson.svg: an illustrated person
(Avataaars by Pablo Stanley, see README.md) framed like a webcam, on pure green (Matte Studio takes the alpha from
the green, so it is also the reference for the numeric test of the cut-out).

The SVG is drawn by a headless Microsoft Edge or Google Chrome (no Python SVG library needed), 800 px tall, centred
and resting on the bottom edge. Smaller or bigger, the cut-out network (RVM) is less sure of a cartoon head: at
800 px it cuts it as well as a photo (IoU > 0.99 over light, grey and dark walls, with the sensor noise that
PersonCompositor adds); at 1000 px the IoU falls to 0.6-0.85.

Usage: python Tools/TestPerson/render_test_person.py [browser.exe]
"""
import os
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SVG = ROOT / "Tools" / "TestPerson" / "TestPerson.svg"
OUT = ROOT / "Assets" / "Shared" / "Resources" / "TestPerson.png"
W, H, SIZE = 1920, 1080, 800
BROWSERS = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]

browser = sys.argv[1] if len(sys.argv) > 1 else next((b for b in BROWSERS if os.path.exists(b)), None)
if browser is None:
    sys.exit("No Edge or Chrome found: pass the path of one")

page = (f"<html><body style='margin:0;width:{W}px;height:{H}px;background:#00ff00;overflow:hidden'>"
        f"<img src='{SVG.as_uri()}' style='position:absolute;left:{(W - SIZE) // 2}px;top:{H - SIZE}px;"
        f"width:{SIZE}px;height:{SIZE}px'></body></html>")
with tempfile.TemporaryDirectory() as tmp:
    html = Path(tmp) / "test_person.html"
    html.write_text(page, encoding="utf-8")
    subprocess.run([browser, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
                    f"--window-size={W},{H}", "--allow-file-access-from-files", f"--screenshot={OUT}", html.as_uri()],
                   check=True, capture_output=True)
print(OUT)
