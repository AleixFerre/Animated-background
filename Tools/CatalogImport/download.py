"""Baja de Poly Pizza el GLB de cada pieza de pieces.py a <carpeta>/<categoría>__<nombre>.glb.
Uso: python Tools/CatalogImport/download.py <carpeta>
Va despacio a propósito: Poly Pizza contesta 429 si se le piden muchas seguidas.
"""
import os, re, sys, time, urllib.error, urllib.request
sys.path.insert(0, os.path.dirname(__file__))
from pieces import PIECES, MODELS

out = sys.argv[1]
os.makedirs(out, exist_ok=True)


def get(url):
    for attempt in range(8):
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
            data = urllib.request.urlopen(req, timeout=60).read()
            time.sleep(1.5)
            return data
        except urllib.error.HTTPError as e:
            if e.code != 429:
                raise
            time.sleep(10 * (attempt + 1))
    raise RuntimeError("Poly Pizza sigue contestando 429: " + url)


for pid in PIECES:
    dest = os.path.join(out, pid.replace("/", "__") + ".glb")
    if os.path.exists(dest):
        continue
    html = get("https://poly.pizza/m/" + MODELS[pid]).decode("utf-8")
    glb = re.search(r"https://static\.poly\.pizza/[0-9a-f-]+\.glb", html)
    if not glb:
        raise RuntimeError("Sin GLB en la página de " + pid)
    open(dest, "wb").write(get(glb.group(0)))
    print(pid, os.path.getsize(dest))
