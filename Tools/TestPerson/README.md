# Persona de prueba

`Assets/Shared/Resources/TestPerson.png` es la "Persona de prueba" de la sección Cámara del
estudio, una opción más junto a las cámaras (ver `PersonCompositor`): una persona realista encuadrada como una
webcam, sobre verde puro. El programa saca su alfa del verde, la pone delante de una pared (con ruido
de sensor) y la pasa por el mismo recorte que la webcam (`PersonSegmenter`). En el Editor, Play
empieza siempre con ella. Con el alfa del verde como referencia, Tools › Animated Background ›
Prueba numérica del recorte mide la calidad del recorte sobre varios fondos (`PersonSegmentationTest`).

Se genera con `render_test_person.py` en Blender (sin interfaz), a partir de los assets CC0 de
MakeHuman (malla base, targets, piel, pelo, cejas, pestañas, ojos y ropa), leídos directamente
de sus archivos; no hace falta instalar ningún complemento.

1. Descarga y descomprime en una misma carpeta:
   - `data/3dobjs/base.obj` y `data/targets/macrodetails/` del complemento MPFB
     (https://extensions.blender.org/add-ons/mpfb/, el .zip es un archivo normal).
   - El paquete de assets del sistema (CC0):
     https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip
2. `blender -b --factory-startup --python render_test_person.py -- <carpeta> <TestPerson.png>`

Licencia de los assets de MakeHuman: CC0.
