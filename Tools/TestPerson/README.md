# Persona de prueba

`Assets/Shared/Editor/TestPerson.png` es lo que usa el Editor en Play en vez de la cámara
(ver `PersonCompositor`): una persona realista encuadrada como una webcam, sobre verde puro, como
la entrega NVIDIA Broadcast. La build no la incluye; siempre usa la cámara.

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
